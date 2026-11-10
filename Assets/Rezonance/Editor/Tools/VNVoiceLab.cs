// REZONANCE VN EDITOR - the voice lab.
// The Editor handed over a real orchestral sample set (thousands of mp3 files, kept outside the project because
// of its size) and asked which of them can carry a spoken line. That question cannot be answered from file names:
// the length column in those names is the note that was played, not the recording, so a "025" double bass rings
// for two seconds and a "very-long" guitar is the only place its pluck lives at all. The only honest measurement
// is the waveform.
//
// Unity owns the decoder, so this tool does the reading the Node scripts cannot: stage a candidate manifest into
// an importable folder, decompress it, and measure attack, decay, loudness, brightness and the pitch that actually
// came off the microphone. Everything else in the pipeline stays in Node; this file is the seam between them.
//
// Two of its passes write, and only they do. Bake Real Voice Bank is the one that fills the shipped bank with the
// recorded notes (Assets/Rezonance/Resources/Rezonance/audio/voice/vr_*.wav) and is the last thing in the project
// that ever looks at the sample pack; the audition pass writes listenable wavs into the Audition folder. The
// manifest, the report and the staged copies live outside Resources, and the staging folder is disposable by
// design.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using Rezonance.VN.Core;
using Rezonance.VN.Import;
using Rezonance.VN.Presentation;

namespace Rezonance.VN.Tools
{
    /// <summary>One row of the candidate manifest written by tmp/voice_manifest.cjs.</summary>
    [Serializable]
    public sealed class VNVoiceCandidate
    {
        public string id;
        public string instrument;
        public int midi;
        public string note;
        public string length;

        /// <summary>How hard the note was played. The manifest key is "dyn" because dynamic is a C# keyword.</summary>
        public string dyn;
        public string technique;
        public string file;
        public string src;
    }

    /// <summary>Stages and measures the candidate samples. Called from execute_code, no menu needed.</summary>
    public static class VNVoiceLab
    {
        /// <summary>Parsed manifest; only the items array is read.</summary>
        [Serializable]
        private sealed class CandidateFile
        {
            public int count;
            public List<VNVoiceCandidate> items;
        }

        const string LogArea = "voicelab";
        const string StageFolder = "Assets/Rezonance/VoiceLab";

        /// <summary>Where the shipped voice bank lives, as an asset path rather than a Resources address.</summary>
        const string BankFolder = "Assets/Rezonance/Resources/Rezonance/audio/voice";

        /// <summary>
        /// Copies every candidate into the importable staging folder and imports it decompressed and mono, so
        /// the measurement pass below reads real samples instead of a compressed stream. Idempotent.
        /// </summary>
        public static string Stage(string manifestPath)
        {
            var items = ReadManifest(manifestPath);
            if (!Directory.Exists(StageFolder)) Directory.CreateDirectory(StageFolder);
            var copied = 0;
            var missing = 0;
            foreach (var item in items)
            {
                var target = StagedPath(item);
                if (!File.Exists(item.src)) { missing++; continue; }
                var needsCopy = !File.Exists(target) ||
                    new FileInfo(target).Length != new FileInfo(item.src).Length;
                if (needsCopy)
                {
                    File.Copy(item.src, target, true);
                    AssetDatabase.ImportAsset(target, ImportAssetOptions.ForceSynchronousImport);
                }
                if (!ConfigureImporter(target)) continue;
                copied++;
            }
            var message = "staged " + copied + " of " + items.Count + ", missing source " + missing;
            VNLog.Info(LogArea, message);
            return message;
        }

        /// <summary>
        /// Measures every staged clip and writes one CSV row per candidate. The columns are what a voice blip
        /// actually needs: how long until it is audible, how long it stays audible, how loud it is against the
        /// rest of the bank, how bright it reads, and which pitch it really sang.
        /// </summary>
        public static string Measure(string manifestPath, string reportPath)
        {
            var items = ReadManifest(manifestPath);
            var sb = new StringBuilder();
            sb.AppendLine("id,instrument,midi,note,length,dynamic,technique,seconds,peak,rms," +
                          "startMs,onsetMs,attackMs,audibleMs,decay20Ms,decay40Ms,earlyShare,hfRatio,f0Hz,cents,pitchConf");
            var measured = 0;
            foreach (var item in items)
            {
                var target = StagedPath(item);
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(target);
                if (clip == null) { sb.AppendLine(Csv(item) + ",NOT-IMPORTED"); continue; }
                var frames = clip.samples;
                var data = new float[frames * Math.Max(1, clip.channels)];
                clip.GetData(data, 0);
                if (clip.channels > 1)
                {
                    // forceToMono normally does this on import; if the importer is still stereo the fold has to
                    // own the buffer length too, or every metric below reads a tail of invented silence.
                    FoldStereo(data, clip.channels);
                    var folded = new float[frames];
                    Array.Copy(data, folded, frames);
                    data = folded;
                }
                var m = Metrics(data, clip.frequency, item.midi);
                sb.AppendLine(Csv(item) + "," + Num(m, "seconds") + "," + Num(m, "peak") + "," + Num(m, "rms") +
                    "," + Num(m, "startMs") + "," + Num(m, "onsetMs") + "," + Num(m, "attackMs") + "," +
                    Num(m, "audibleMs") + "," + Num(m, "decay20Ms") + "," + Num(m, "decay40Ms") + "," +
                    Num(m, "earlyShare") + "," + Num(m, "hfRatio") + "," + Num(m, "f0Hz") + "," +
                    Num(m, "cents") + "," + Num(m, "pitchConf"));
                measured++;
            }
            var folder = Path.GetDirectoryName(reportPath);
            if (!string.IsNullOrEmpty(folder) && !Directory.Exists(folder)) Directory.CreateDirectory(folder);
            File.WriteAllText(reportPath, sb.ToString(), new UTF8Encoding(false));
            var message = "measured " + measured + " of " + items.Count + " -> " + reportPath;
            VNLog.Info(LogArea, message);
            return message;
        }

        /// <summary>
        /// Read the file as the player will not have to: mono, at its own rate, already in memory. Doing this
        /// on import is what makes one measurement pass cheap over a hundred candidates.
        /// </summary>
        private static bool ConfigureImporter(string path)
        {
            var importer = AssetImporter.GetAtPath(path) as AudioImporter;
            if (importer == null) return false;
            var settings = importer.defaultSampleSettings;
            settings.loadType = AudioClipLoadType.DecompressOnLoad;
            settings.sampleRateSetting = 0;
            importer.forceToMono = true;
            importer.defaultSampleSettings = settings;
            importer.SaveAndReimport();
            return true;
        }

        private static List<VNVoiceCandidate> ReadManifest(string manifestPath)
        {
            var json = File.ReadAllText(manifestPath);
            var parsed = JsonUtility.FromJson<CandidateFile>(json);
            if (parsed == null || parsed.items == null) return new List<VNVoiceCandidate>();
            return parsed.items;
        }

        private static string StagedPath(VNVoiceCandidate item)
        {
            var safe = string.IsNullOrEmpty(item.id) ? item.file : item.id;
            foreach (var c in Path.GetInvalidFileNameChars()) safe = safe.Replace(c, '-');
            // The sample pack is mp3 and the shipped bank is wav; the staged copy keeps whatever the source was,
            // because an importer that has to guess the container from a lie in the name is not a measurement.
            var ext = Path.GetExtension(item.src);
            if (string.IsNullOrEmpty(ext)) ext = ".mp3";
            return StageFolder + "/" + safe + ext;
        }

        private static string Csv(VNVoiceCandidate item)
        {
            return string.Join(",", new[]
            {
                item.id, item.instrument, item.midi.ToString(CultureInfo.InvariantCulture), item.note,
                item.length, item.dyn, item.technique,
            });
        }

        private static string Num(Dictionary<string, float> m, string key)
        {
            float v;
            return m.TryGetValue(key, out v) ? v.ToString("0.####", CultureInfo.InvariantCulture) : "";
        }

        private static void FoldStereo(float[] data, int channels)
        {
            if (channels < 2) return;
            var n = data.Length / channels;
            for (var i = 0; i < n; i++)
                data[i] = (data[i * channels] + data[i * channels + 1]) * 0.5f;
        }

        /// <summary>
        /// Envelope and pitch of one mono buffer. The window is 5 ms because a blip is timed in tens of
        /// milliseconds; the pitch search takes the window with the most energy inside the first third, which
        /// is where a real recording has stopped breathing and has not yet started to decay.
        /// </summary>
        private static Dictionary<string, float> Metrics(float[] x, int sampleRate, int expectedMidi)
        {
            var m = new Dictionary<string, float>(StringComparer.Ordinal);
            var n = x.Length;
            if (n < 64 || sampleRate <= 0) { m["seconds"] = n / (float)Math.Max(1, sampleRate); return m; }
            var win = Math.Max(16, (int)(sampleRate * 0.005f));
            var peak = 0f;
            var peakIdx = 0;
            var energy = 0f;
            for (var i = 0; i < n; i++)
            {
                var a = Math.Abs(x[i]);
                energy += x[i] * x[i];
                if (a <= peak) continue;
                peak = a;
                peakIdx = i;
            }
            var rms = (float)Math.Sqrt(energy / n);

            // One 5 ms RMS ladder, reused for every time marker. The markers are read against the loudest
            // window rather than against the single loudest sample, because a sample peak is one spike and a
            // note is what the player hears.
            var windows = n / win;
            var level = new float[windows];
            var peakLevel = 0f;
            var peakWindow = 0;
            for (var w = 0; w < windows; w++)
            {
                var s = 0f;
                for (var i = 0; i < win; i++) { var v = x[w * win + i]; s += v * v; }
                level[w] = (float)Math.Sqrt(s / win);
                if (level[w] <= peakLevel) continue;
                peakLevel = level[w];
                peakWindow = w;
            }
            var onset = 0;
            var start = 0;
            var onsetLevel = peakLevel * 0.1f;
            for (var w = 0; w < windows; w++)
            {
                if (level[w] < onsetLevel) continue;
                onset = w;
                break;
            }
            for (var i = 0; i < n; i++) { if (Math.Abs(x[i]) > peak * 0.01f) { start = i; break; } }
            var to20 = n;
            var to40 = n;
            var audible = 0f;
            var p20 = peakLevel * 0.1f;
            var p40 = peakLevel * 0.01f;
            for (var w = peakWindow; w < windows; w++)
            {
                if (to20 == n && level[w] < p20) to20 = w * win;
                if (to40 == n && level[w] < p40) to40 = w * win;
                if (level[w] >= p40) audible = (w + 1) * win;
            }
            var early = 0f;
            var earlyWindows = Math.Min(windows, (int)(0.08f * sampleRate / win));
            for (var w = 0; w < earlyWindows; w++) early += level[w] * level[w];
            var earlyShare = energy > 0f ? early * win / energy : 0f;
            var diffEnergy = 0f;
            for (var i = 1; i < n; i++) { var d = x[i] - x[i - 1]; diffEnergy += d * d; }
            var hf = energy > 0f ? diffEnergy / (2f * energy) : 0f;

            var f0 = 0f;
            var conf = 0f;
            var expected = 440.0 * Math.Pow(2.0, (expectedMidi - 69) / 12.0);
            var wlen = 4096;
            // The window has to hold a few periods of the note it is asked about, and it has to fit inside the
            // clip. A baked sharp blip is 120 ms, which is shorter than the fixed window, so the window shrinks;
            // where even the shrunken window cannot hold three periods the pitch stays zero, and zero means
            // "this clip is too short to be measured", never "this clip is out of tune".
            var periods = expected > 0.0 ? (int)(3.0 * sampleRate / expected) : 0;
            if (wlen > n / 2) wlen = n / 2;
            if (periods > 0 && wlen < periods) wlen = 0;
            if (wlen >= 1024 && expected > 0.0)
            {
                var best = -1;
                var bestScore = 0f;
                var from = onset * win;
                var scan = Math.Min(n - wlen, from + Math.Max(sampleRate / 10, wlen * 2));
                for (var pos = from; pos + wlen < n && pos <= scan; pos += wlen / 2)
                {
                    var score = 0f;
                    for (var i = 0; i < wlen; i++) score += x[pos + i] * x[pos + i];
                    if (score > bestScore) { best = pos; bestScore = score; }
                }
                if (best >= 0) f0 = PitchNear(x, best, wlen, sampleRate, expected, out conf);
            }
            var cents = 0f;
            if (f0 > 0f)
                cents = (float)(1200.0 * Math.Log((double)f0 / expected) / Math.Log(2.0));
            m["seconds"] = n / (float)sampleRate;
            m["peak"] = peak;
            m["peakRms"] = peakLevel;
            m["rms"] = rms;
            m["startMs"] = start * 1000f / sampleRate;
            m["onsetMs"] = onset * 1000f / sampleRate;
            m["attackMs"] = (peakWindow - onset) * win * 1000f / sampleRate;
            m["audibleMs"] = audible * 1000f / sampleRate;
            m["decay20Ms"] = (to20 - peakWindow * win) * 1000f / sampleRate;
            m["decay40Ms"] = (to40 - peakWindow * win) * 1000f / sampleRate;
            m["earlyShare"] = earlyShare;
            m["hfRatio"] = hf;
            m["f0Hz"] = f0;
            m["cents"] = cents;
            m["pitchConf"] = conf;
            return m;
        }

        /// <summary>
        /// Autocorrelation restricted to plus or minus five semitones of the note the file claims. The
        /// restriction is the point: an unrestricted search always prefers the shortest lag, because neighbouring
        /// samples correlate with each other, and that is how a two-second double bass got reported as 1422 Hz
        /// before the band existed. The peak is interpolated from the neighbouring lags so that cents mean the
        /// tuning and not the quantisation of the lag grid.
        /// </summary>
        private static float PitchNear(float[] x, int pos, int len, int sampleRate, double expectedHz,
                                       out float confidence)
        {
            confidence = 0f;
            var centre = sampleRate / expectedHz;
            var minLag = (int)(centre / Math.Pow(2.0, 5.0 / 12.0));
            var maxLag = (int)(centre * Math.Pow(2.0, 5.0 / 12.0));
            if (minLag < 2) minLag = 2;
            if (maxLag > len / 2) maxLag = len / 2;
            if (maxLag <= minLag) return 0f;
            var e0 = 0f;
            for (var i = 0; i < len; i++) e0 += x[pos + i] * x[pos + i];
            if (e0 <= 0f) return 0f;
            var bestLag = 0;
            var bestVal = -1f;
            for (var lag = minLag; lag <= maxLag; lag++)
            {
                var norm = CorrelationAt(x, pos, len, lag, e0);
                if (norm <= bestVal) continue;
                bestVal = norm;
                bestLag = lag;
            }
            confidence = bestVal < 0f ? 0f : bestVal;
            if (bestLag <= 0 || bestVal < 0.3f) return 0f;
            var refined = (double)bestLag;
            var a = CorrelationAt(x, pos, len, bestLag - 1, e0);
            var c = CorrelationAt(x, pos, len, bestLag + 1, e0);
            var denom = a - 2f * bestVal + c;
            if (Math.Abs(denom) > 1e-6f)
            {
                var shift = 0.5f * (a - c) / denom;
                if (shift > -1f && shift < 1f) refined += shift;
            }
            return (float)(sampleRate / refined);
        }

        /// <summary>One normalised autocorrelation point; the same maths the search above uses.</summary>
        private static float CorrelationAt(float[] x, int pos, int len, int lag, float e0)
        {
            if (lag < 1 || len - lag < 16) return 0f;
            var s = 0f;
            var en = 0f;
            for (var i = 0; i < len - lag; i++)
            {
                s += x[pos + i] * x[pos + i + lag];
                en += x[pos + i + lag] * x[pos + i + lag];
            }
            return s / (float)(Math.Sqrt((double)(e0 * Math.Max(en, 1e-9f))) + 1e-9);
        }

        // ------------------------------------------------------------------------ audition

        /// <summary>
        /// The lab's answer to "which real instrument plays which character", and the measurements behind it.
        /// HISTORICAL: this A/B/C pass is the woodwind experiment of 06.11, kept so the numbers can be re-run.
        /// The shipped score no longer waits on it - the palette answers with eight string families
        /// (VNVoiceScore.Instruments), three of which have recordings from the sample pack
        /// (VNVoiceScore.RealFamilies: double bass, guitar, mandolin), and the switch the reader actually has is
        /// VNSettings.voiceTimbre. Nothing below is consulted by the game.
        ///   bassoon - the operator. The only family that reaches his coldest cadence (B1, the phrygian shift of
        ///     "cold") and stays inside half a semitone doing it: every probe read between -4 and +13 cents, where
        ///     tuba bent 44 cents flat on Ds3 and the bass clarinet has no B1 at all.
        ///   clarinet - the inner voice. Full coverage of the player's cadences, 15 to 65 ms attack, and its
        ///     brightness falls as it goes down (0.003 in the chalumeau against 0.02 at E4), so a sad line
        ///     arrives veiled and a happy one arrives open without the score changing anything but the note.
        ///   oboe - Глория. The brightest family in the pack by a factor of two and forward in the mix, quick at
        ///     her low notes and singing at her high ones, which is the character card read as an envelope.
        /// Rejected with numbers: saxophone (four probes of five more than a third of a tone off, and a score
        /// whose notes are identities cannot be sung by an instrument that will not hold them), viola (140-254 ms
        /// of bow before the note exists), trumpet (510-700 ms audible, so a fast line stops being a line),
        /// guitar, mandolin and banjo (the pack recorded them only as very-long notes: there is no short pluck
        /// in this library at all), double bass (one to two seconds of ring per note).
        /// The shipped score does not know these names yet, so the mapping lives here and in the audition files
        /// until the Editor has listened.
        /// </summary>
        private static readonly Dictionary<string, string> RealFamily =
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                { "operator", "bassoon" },
                { "player", "clarinet" },
                { "gloria", "oboe" },
            };

        private static readonly string[] AuditionVoices = { "operator", "player", "gloria" };
        private static readonly string[] AuditionEmotions = { "neutral", "angry", "soft" };
        private static readonly string[] AuditionVariants = { "A_bank", "B_real", "C_hybrid" };

        /// <summary>Spacing of the rendered line: a little under a third of a second per two characters.</summary>
        private const float BlipSpacing = 0.11f;
        private const int BlipCount = 10;
        private const int RenderRate = 44100;
        private const float RenderPeak = 0.62f;

        /// <summary>
        /// Renders the same spoken line three ways so the choice of instrument can be heard instead of argued
        /// about. A is what the game does now (the baked plucked bank); B is the whole line on the real
        /// instrument, cut to the same note lengths so the only difference is timbre; C is today's line with a
        /// real instrument only on the cadence, which is where a long note belongs.
        /// Nothing here touches the shipped bank: the files land in the folder the Editor can listen from.
        /// </summary>
        public static string Audition(string packRoot, string outFolder)
        {
            if (!Directory.Exists(outFolder)) Directory.CreateDirectory(outFolder);
            var pcm = new Dictionary<AudioClip, float[]>(0);
            var problems = new List<string>();
            var written = 0;

            foreach (var voice in AuditionVoices)
            {
                var profile = VNVoiceScore.ProfileFor(voice);
                if (profile == null) { problems.Add("no profile for " + voice); continue; }
                var family = RealFamily[voice];
                foreach (var emotion in AuditionEmotions)
                {
                    var mode = VNVoiceScore.EmotionFor(emotion);
                    foreach (var variant in AuditionVariants)
                    {
                        var name = "audition_" + voice + "_" + emotion + "_" + variant;
                        var clip = variant == "A_bank"
                            ? RenderBank(profile, mode, pcm)
                            : variant == "B_real"
                                ? RenderReal(packRoot, family, profile, mode, true, pcm, problems, name)
                                : RenderReal(packRoot, family, profile, mode, false, pcm, problems, name);
                        if (clip == null) continue;
                        var file = Path.Combine(outFolder, name + ".wav");
                        WriteWav(file, clip, RenderRate);
                        written++;
                    }
                }
            }

            WriteAuditionNotes(outFolder);
            var message = "audition: wrote " + written + " files -> " + outFolder +
                (problems.Count == 0 ? "" : ", notes " + problems.Count);
            VNLog.Info(LogArea, message);
            foreach (var p in problems) VNLog.Info(LogArea, "  " + p);
            return message;
        }

        /// <summary>
        /// Menu entry so the tool is usable without the bridge. The pack is the project's own SamplePack/ when it
        /// holds the families the score names; the per-machine folder in the settings is only an override, and the
        /// panel opens when neither is there. The bank the game plays is baked into Resources, so nothing else in
        /// the project ever needs the sample set.
        /// </summary>
        [MenuItem("Rezonance/Voice/Audition Real Instruments")]
        public static void AuditionFromMenu()
        {
            var settings = VNImportSettings.LoadOrCreate();
            var pack = RememberPack(settings);
            if (string.IsNullOrEmpty(pack))
            {
                VNLog.Info(LogArea, "audition cancelled - no sample pack folder. The baked bank in " +
                                    BankFolder + " is what the game plays; this tool only compares it with real recordings.");
                return;
            }

            var outFolder = VNImportSettings.ToAbsolute(
                string.IsNullOrEmpty(settings.auditionFolder) ? "Audition" : settings.auditionFolder);
            Audition(pack, outFolder);
        }

        /// <summary>
        /// The pack the voice lab will read right now: the copy the project carries, the folder recorded in the
        /// settings, or a folder the editor picks in the panel. A picked folder is remembered project-relatively
        /// when it lies inside the project, so the settings asset never grows a machine path of its own.
        /// </summary>
        static string RememberPack(VNImportSettings settings)
        {
            var pack = settings.SamplePackAbsolute();
            if (string.IsNullOrEmpty(pack))
                pack = EditorUtility.OpenFolderPanel("Sample pack folder",
                    VNImportSettings.ProjectRoot, string.Empty);
            if (string.IsNullOrEmpty(pack)) return string.Empty;
            if (!Directory.Exists(pack))
            {
                VNLog.Warn(LogArea, "sample pack not found: " + pack);
                return string.Empty;
            }

            var insideProject = VNImportSettings.IsInsideProject(pack);
            var asStored = (insideProject ? VNImportSettings.ToProjectRelative(pack) : pack).Replace('\\', '/');
            var defaultLocal = VNImportSettings.DefaultSamplePackPath;
            if (asStored != settings.samplePackFolder && asStored != defaultLocal)
            {
                settings.samplePackFolder = asStored;
                EditorUtility.SetDirty(settings);
                AssetDatabase.SaveAssets();
            }
            return insideProject ? VNImportSettings.ToAbsolute(asStored) : asStored;
        }

        private static float[] RenderBank(VNVoiceProfile profile, VNVoiceEmotion mode,
                                          Dictionary<AudioClip, float[]> pcm)
        {
            var total = (int)((BlipCount * BlipSpacing + 0.6f) * RenderRate);
            var mix = new float[total];
            for (var i = 0; i < BlipCount; i++)
            {
                var midi = VNVoiceScore.NoteFor(profile, mode, i);
                var clip = LoadBank(VNVoiceScore.Cue(profile.Instrument, midi, mode.Articulation), pcm);
                AddToMix(mix, Whole(clip, pcm), (int)(i * BlipSpacing * RenderRate), 1f);
            }
            var cadence = LoadBank(VNVoiceScore.Cue(profile.Instrument,
                VNVoiceScore.CadenceNoteFor(profile, mode), mode.Articulation), pcm);
            AddToMix(mix, Whole(cadence, pcm), (int)(BlipCount * BlipSpacing * RenderRate), 1f);
            return Normalize(mix);
        }

        /// <summary>
        /// The same line on one real instrument. When wholeLine is false the blips stay as the bank plays them
        /// and only the cadence is borrowed from the instrument, which is the hybrid the lab recommends.
        /// </summary>
        private static float[] RenderReal(string packRoot, string family, VNVoiceProfile profile,
                                          VNVoiceEmotion mode, bool wholeLine, Dictionary<AudioClip, float[]> pcm,
                                          List<string> problems, string name)
        {
            var total = (int)((BlipCount * BlipSpacing + 0.8f) * RenderRate);
            var mix = new float[total];
            var blipLen = BlipSeconds(mode.Articulation);
            var cadenceLen = CadenceSeconds(mode.Articulation);

            for (var i = 0; i < BlipCount; i++)
            {
                var midi = VNVoiceScore.NoteFor(profile, mode, i);
                var start = (int)(i * BlipSpacing * RenderRate);
                if (!wholeLine)
                {
                    var clip = LoadBank(VNVoiceScore.Cue(profile.Instrument, midi, mode.Articulation), pcm);
                    AddToMix(mix, Whole(clip, pcm), start, 1f);
                    continue;
                }
                var real = LoadReal(packRoot, family, midi, pcm, problems);
                if (real == null)
                {
                    var clip = LoadBank(VNVoiceScore.Cue(profile.Instrument, midi, mode.Articulation), pcm);
                    AddToMix(mix, Whole(clip, pcm), start, 1f);
                    continue;
                }
                AddToMix(mix, Envelope(real, pcm, blipLen), start, 1f);
            }

            var cadStart = (int)(BlipCount * BlipSpacing * RenderRate);
            var cadMidi = VNVoiceScore.CadenceNoteFor(profile, mode);
            var cad = LoadReal(packRoot, family, cadMidi, pcm, problems);
            if (cad == null)
            {
                problems.Add(name + ": no real cadence at " + cadMidi + ", the bank note was used");
                var clip = LoadBank(VNVoiceScore.Cue(profile.Instrument, cadMidi, mode.Articulation), pcm);
                AddToMix(mix, Whole(clip, pcm), cadStart, 1f);
            }
            else
            {
                AddToMix(mix, Envelope(cad, pcm, cadenceLen), cadStart, 1f);
            }
            return Normalize(mix);
        }

        /// <summary>
        /// A real note cut to the length the baked bank uses for the same articulation. Without the cut the
        /// comparison would be between an envelope and a timbre instead of between two timbres.
        /// </summary>
        private static float BlipSeconds(string articulation)
        {
            if (articulation == VNVoiceScore.Mellow) return 0.24f;
            if (articulation == VNVoiceScore.Sharp) return 0.12f;
            return 0.18f;
        }

        /// <summary>The cadence may breathe: it is the one place a long note is not in anybody's way.</summary>
        private static float CadenceSeconds(string articulation)
        {
            if (articulation == VNVoiceScore.Mellow) return 0.46f;
            if (articulation == VNVoiceScore.Sharp) return 0.30f;
            return 0.38f;
        }

        private static AudioClip LoadBank(string cue, Dictionary<AudioClip, float[]> pcm)
        {
            if (string.IsNullOrEmpty(cue)) return null;
            var path = BankFolder + "/" + cue + ".wav";
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            if (clip != null) Pcm(clip, pcm);
            return clip;
        }

        private static readonly Dictionary<string, List<string>> PackFiles =
            new Dictionary<string, List<string>>(StringComparer.Ordinal);
        private static readonly Dictionary<string, AudioClip> RealClips =
            new Dictionary<string, AudioClip>(StringComparer.Ordinal);

        /// <summary>
        /// The pack file chosen for one note of one family, staged and imported the way the lab stages
        /// everything else. Preference is shortness first (025, then 05), then staccato over normal, then the
        /// middle dynamics: the same rule that built the candidate manifest, written down here so the audition
        /// and the measurement cannot pick different recordings of the same note.
        /// </summary>
        private static AudioClip LoadReal(string packRoot, string family, int midi,
                                          Dictionary<AudioClip, float[]> pcm, List<string> problems)
        {
            var key = family + "_" + midi;
            AudioClip cached;
            if (RealClips.TryGetValue(key, out cached)) return cached;

            List<string> list;
            if (!PackFiles.TryGetValue(family, out list))
            {
                var dir = Path.Combine(packRoot, family);
                list = Directory.Exists(dir)
                    ? new List<string>(Directory.GetFiles(dir, "*.mp3", SearchOption.AllDirectories))
                    : new List<string>();
                PackFiles[family] = list;
            }

            var best = "";
            var bestScore = int.MaxValue;
            foreach (var f in list)
            {
                var parts = Path.GetFileNameWithoutExtension(f).Split('_');
                if (parts.Length < 5) continue;
                if (NoteToMidi(parts[1]) != midi) continue;
                var score = LengthRank(parts[2]) * 100 + TechRank(parts[4]) * 10 + DynRank(parts[3]);
                if (score >= bestScore) continue;
                bestScore = score;
                best = f;
            }
            if (string.IsNullOrEmpty(best))
            {
                problems.Add("no pack file for " + family + " at " + MidiToNote(midi) + " (" + midi + ")");
                RealClips[key] = null;
                return null;
            }

            if (!Directory.Exists(StageFolder)) Directory.CreateDirectory(StageFolder);
            var staged = StageFolder + "/real_" + key + Path.GetExtension(best);
            if (!File.Exists(staged) || new FileInfo(staged).Length != new FileInfo(best).Length)
            {
                File.Copy(best, staged, true);
                AssetDatabase.ImportAsset(staged, ImportAssetOptions.ForceSynchronousImport);
            }
            ConfigureImporter(staged);
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(staged);
            if (clip == null) problems.Add("staged clip did not import: " + staged);
            else Pcm(clip, pcm);
            RealClips[key] = clip;
            return clip;
        }

        /// <summary>Decoded, folded, resampled mono of one clip; every read of the same clip shares it.</summary>
        private static float[] Pcm(AudioClip clip, Dictionary<AudioClip, float[]> pcm)
        {
            if (clip == null) return null;
            float[] cached;
            if (pcm.TryGetValue(clip, out cached)) return cached;
            var frames = clip.samples;
            var channels = Math.Max(1, clip.channels);
            var data = new float[frames * channels];
            clip.GetData(data, 0);
            if (channels > 1) FoldStereo(data, channels);
            var mono = new float[frames];
            Array.Copy(data, mono, frames);
            if (clip.frequency != RenderRate) mono = Resample(mono, clip.frequency, RenderRate);
            pcm[clip] = mono;
            return mono;
        }

        private static float[] Whole(AudioClip clip, Dictionary<AudioClip, float[]> pcm)
        {
            return clip == null ? null : Pcm(clip, pcm);
        }

        /// <summary>
        /// The first seconds of a real note, from the moment it stops being air, with the last quarter faded
        /// so the cut does not click. The onset comes from the same measurement the report is built on.
        /// </summary>
        private static float[] Envelope(AudioClip clip, Dictionary<AudioClip, float[]> pcm, float seconds)
        {
            var x = Pcm(clip, pcm);
            if (x == null || x.Length < 64) return null;
            var m = Metrics(x, RenderRate, 0);
            var onset = (int)(m.ContainsKey("onsetMs") ? m["onsetMs"] * RenderRate / 1000f : 0);
            if (onset > x.Length / 2) onset = 0;
            var take = Math.Min((int)(seconds * RenderRate), x.Length - onset);
            if (take < 16) take = Math.Min((int)(seconds * RenderRate), x.Length);
            var y = new float[take];
            Array.Copy(x, onset, y, 0, take);
            var fade = Math.Max(16, (int)(take * 0.3f));
            for (var i = 0; i < fade; i++)
            {
                var t = (float)(0.5 - 0.5 * Math.Cos(Math.PI * i / fade));
                y[take - fade + i] *= t;
            }
            return y;
        }

        /// <summary>One note laid over the render at its own moment; the mix is where the overlap becomes audible.</summary>
        private static void AddToMix(float[] mix, float[] src, int start, float gain)
        {
            if (src == null) return;
            if (start < 0) start = 0;
            for (var i = 0; i < src.Length && start + i < mix.Length; i++)
                mix[start + i] += src[i] * gain;
        }

        private static float[] Normalize(float[] mix)
        {
            var peak = 0f;
            for (var i = 0; i < mix.Length; i++)
            {
                var a = Math.Abs(mix[i]);
                if (a > peak) peak = a;
            }
            if (peak <= 1e-5f) return mix;
            var g = RenderPeak / peak;
            for (var i = 0; i < mix.Length; i++) mix[i] *= g;
            return mix;
        }

        private static float[] Resample(float[] src, int fromRate, int toRate)
        {
            if (fromRate == toRate || src.Length == 0) return src;
            var n = (int)((long)src.Length * toRate / fromRate);
            var y = new float[Math.Max(1, n)];
            var ratio = fromRate / (float)toRate;
            for (var i = 0; i < y.Length; i++)
            {
                var s = i * ratio;
                var i0 = (int)s;
                var i1 = Math.Min(src.Length - 1, i0 + 1);
                i0 = Math.Min(i0, src.Length - 1);
                y[i] = src[i0] + (src[i1] - src[i0]) * (s - (int)s);
            }
            return y;
        }

        private static void WriteWav(string file, float[] x, int rate)
        {
            var bytes = new byte[44 + x.Length * 2];
            WriteAscii(bytes, 0, "RIFF");
            WriteInt(bytes, 4, 36 + x.Length * 2);
            WriteAscii(bytes, 8, "WAVE");
            WriteAscii(bytes, 12, "fmt ");
            WriteInt(bytes, 16, 16);
            WriteShort(bytes, 20, 1);
            WriteShort(bytes, 22, 1);
            WriteInt(bytes, 24, rate);
            WriteInt(bytes, 28, rate * 2);
            WriteShort(bytes, 32, 2);
            WriteShort(bytes, 34, 16);
            WriteAscii(bytes, 36, "data");
            WriteInt(bytes, 40, x.Length * 2);
            for (var i = 0; i < x.Length; i++)
            {
                var v = x[i];
                if (v > 1f) v = 1f;
                if (v < -1f) v = -1f;
                WriteShort(bytes, 44 + i * 2, (short)(v * 32767f));
            }
            File.WriteAllBytes(file, bytes);
        }

        private static void WriteAscii(byte[] b, int at, string s)
        {
            for (var i = 0; i < s.Length; i++) b[at + i] = (byte)s[i];
        }

        private static void WriteInt(byte[] b, int at, int v)
        {
            b[at] = (byte)(v & 0xff);
            b[at + 1] = (byte)((v >> 8) & 0xff);
            b[at + 2] = (byte)((v >> 16) & 0xff);
            b[at + 3] = (byte)((v >> 24) & 0xff);
        }

        private static void WriteShort(byte[] b, int at, int v)
        {
            b[at] = (byte)(v & 0xff);
            b[at + 1] = (byte)((v >> 8) & 0xff);
        }

        private static void WriteAuditionNotes(string outFolder)
        {
            var text =
                "РЕЗОНАНС - audition of three characters, one line each, three ways. Historical: this is the\r\n" +
                "woodwind A/B/C experiment of 06.11, kept so it can be re-run. The game does not listen to these\r\n" +
                "files - the shipped timbre is the string palette of eight families, three of which have\r\n" +
                "recordings (double bass / guitar / mandolin), and the reader switches it in the settings.\r\n\r\n" +
                "Every file is the same sentence: ten plucks two characters apart, then the note of the full stop.\r\n" +
                "  A_bank   what the game plays today - the baked plucked bank (bass / nylon / ukulele; the " +
                "other five\r\n" +
                "           families of the palette have no recordings, so they always play from that bank).\r\n" +
                "  B_real   the whole line on the real instrument the lab measured for that character.\r\n" +
                "  C_hybrid today's plucks, with the last note of the line given to the real instrument.\r\n" +
                "The real instruments are: operator - bassoon, inner voice - clarinet, Глория - oboe.\r\n" +
                "Note lengths are matched between A and B, so what you hear is timbre, not duration.\r\n" +
                "Two things the measurement says to listen for: the oboe takes about a tenth of a second before\r\n" +
                "its note exists, so in B Глория is mostly attack; and the bassoon's lowest notes are cut short\r\n" +
                "in B, which is what C exists to avoid - C keeps today's plucks and gives only the full stop to\r\n" +
                "the real instrument, where a long note is not in anybody's way.\r\n";
            File.WriteAllText(Path.Combine(outFolder, "README.txt"), text, new UTF8Encoding(false));
        }

        private static int LengthRank(string length)
        {
            if (length == "025") return 0;
            if (length == "05") return 1;
            if (length == "1") return 2;
            if (length == "15") return 3;
            if (length == "long") return 4;
            if (length == "very-long") return 5;
            return 6;
        }

        private static int TechRank(string tech)
        {
            if (tech == "staccato") return 0;
            if (tech == "normal") return 1;
            return 4;
        }

        private static int DynRank(string dyn)
        {
            if (dyn == "mezzo-forte") return 0;
            if (dyn == "forte") return 1;
            return 3;
        }

        /// <summary>Semitone of the letter at each position of the chromatic scale; the gaps are the sharps.</summary>
        private static readonly int[] LetterSemitone = { 0, -1, 2, -1, 4, 5, -1, 7, -1, 9, -1, 11 };
        private static readonly string[] NoteNames =
            { "C", "Cs", "D", "Ds", "E", "F", "Fs", "G", "Gs", "A", "As", "B" };

        /// <summary>
        /// MIDI of a pack pitch token, the same reading the Node scripts use: A4 is 69, sharps carry an s and
        /// there are no flats. The lookup string is the chromatic scale with the missing naturals left in place,
        /// so the index of a letter is its position in the semitone table below it.
        /// </summary>
        private static int NoteToMidi(string pitch)
        {
            if (string.IsNullOrEmpty(pitch)) return -1;
            var letter = "C_D_EF_G_AB".IndexOf(pitch[0]);
            if (letter < 0) return -1;
            var semi = LetterSemitone[letter];
            var i = 1;
            if (i < pitch.Length && pitch[i] == 's') { semi++; i++; }
            if (i >= pitch.Length) return -1;
            var sign = 1;
            if (pitch[i] == '-') { sign = -1; i++; }
            if (i >= pitch.Length) return -1;
            int octave;
            if (!int.TryParse(pitch.Substring(i), out octave)) return -1;
            return (sign * octave + 1) * 12 + semi;
        }

        private static string MidiToNote(int midi)
        {
            var n = ((midi % 12) + 12) % 12;
            return NoteNames[n] + (midi / 12 - 1);
        }

        // ------------------------------------------------------------------------ real bank

        /// <summary>Sample rate of the shipped bank; every written file is 16 bit mono at this rate.</summary>
        private const int BankRate = 44100;

        /// <summary>
        /// How far a recording may be moved off its own note to fill a hole in the range. Beyond about five
        /// semitones a string stops sounding like itself, so a wider window is worse than the synthesised note
        /// the fallback writes.
        /// </summary>
        private const int MaxTuneSemitones = 6;

        /// <summary>
        /// One mp3 of the pack, read from its name: the pack is titled family_pitch_length_dynamic_technique,
        /// and that title is the only inventory available before the audio is decoded.
        /// </summary>
        private sealed class Take
        {
            public string file;
            public int midi;
            public string length;
            public string dyn;
            public string tech;
        }

        /// <summary>
        /// Which technique a family is allowed to speak with. One technique per family, deliberately: the bank
        /// needs 44 notes of the same instrument to sound like one instrument, and the pack only recorded
        /// pizzicato double bass at fifteen of its forty-four pitches. A character whose line jumps from a pluck
        /// to a bow does not have a voice, he has two, so the bass family is bowed throughout - the articulation
        /// difference is carried by dynamic and by the cut length instead.
        /// The guitar and the mandolin were recorded plucked and stay plucked; their harmonics and tremolo are
        /// excluded for the same reason.
        /// </summary>
        private static readonly Dictionary<string, string[]> FamilyTechnique =
            new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                { "double-bass", new[] { "arco-normal" } },
                { "guitar", new[] { "normal" } },
                { "mandolin", new[] { "normal" } },
            };

        /// <summary>
        /// Preference of dynamic per articulation, best first. This is where an articulation becomes audible on a
        /// real instrument: sharp is the hardest stroke the pack has, mellow is the softest one that still speaks.
        /// </summary>
        private static readonly Dictionary<string, string[]> DynamicRank =
            new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                { MellowName, new[] { "mezzo-piano", "piano", "mezzo-forte", "pianissimo", "forte", "molto-pianissimo", "fortissimo", "cresc-decresc" } },
                { PlainName, new[] { "mezzo-forte", "forte", "piano", "mezzo-piano", "fortissimo", "pianissimo", "molto-pianissimo", "cresc-decresc" } },
                { SharpName, new[] { "fortissimo", "forte", "mezzo-forte", "piano", "mezzo-piano", "pianissimo", "molto-pianissimo", "cresc-decresc" } },
            };

        /// <summary>
        /// Preference of recorded length per articulation, best first. A mellow note is asked to still be ringing
        /// when the cut comes, a sharp one is asked to have ended on its own.
        /// </summary>
        private static readonly Dictionary<string, string[]> LengthRankPerArt =
            new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                { MellowName, new[] { "1", "05", "15", "025", "long", "very-long", "phrase" } },
                { PlainName, new[] { "05", "1", "025", "15", "long", "very-long", "phrase" } },
                { SharpName, new[] { "025", "05", "1", "15", "long", "very-long", "phrase" } },
            };

        // The three articulation constants are declared on the score; these names keep the tables above readable.
        private const string MellowName = VNVoiceScore.Mellow;
        private const string PlainName = VNVoiceScore.Plain;
        private const string SharpName = VNVoiceScore.Sharp;

        /// <summary>
        /// Bakes the recorded bank: every cue the score can reach, written as vr_&lt;instrument&gt;_&lt;midi&gt;_&lt;art&gt;
        /// next to the synthesised one, from the sample pack. The name is the same on purpose - a timbre is
        /// another recording of the same note, so the engine switches banks by prefix and nothing else moves.
        /// <para>
        /// What one file goes through: the take the tables prefer for that pitch and articulation, decoded by
        /// Unity's importer, tuned to the exact midi the cue names, cut from its onset to the length the
        /// synthesised bank uses for that articulation, faded so the cut cannot click, and levelled to the peak
        /// of the cue it replaces, with one shared loudness lift per group because a recording has a worse
        /// crest factor than a synthesised wave and would otherwise arrive quieter in the same mix.
        /// </para>
        /// Nothing in the game reads the pack: this is the last tool that does, and its output is a folder the
        /// project carries itself.
        /// </summary>
        public static string BakeRealBank(string packRoot, string reportPath)
        {
            return BakeRealBank(packRoot, reportPath, null, null);
        }

        /// <param name="progress">Called once per cue with (done, total); the menu uses it for the bar.</param>
        /// <param name="onlyInstrument">One instrument key to bake, or null for every instrument that has a family.</param>
        public static string BakeRealBank(string packRoot, string reportPath, Action<int, int> progress,
                                          string onlyInstrument)
        {
            if (string.IsNullOrEmpty(packRoot) || !Directory.Exists(packRoot))
            {
                var none = "sample pack not found (" + packRoot + "). The bake reads its recordings from " +
                           VNImportSettings.DefaultSamplePackPath + "/ in the project; that folder is missing or " +
                           "holds none of the families the score names, so run " +
                           "Rezonance/Voice/Bake Real Voice Bank and point it at a pack.";
                VNLog.Warn(LogArea, none);
                return none;
            }

            var bankDir = VNImportSettings.ToAbsolute(BankFolder);
            var staged = new List<string>();
            var problems = new List<string>();
            var pcm = new Dictionary<AudioClip, float[]>(0);
            StagedClips.Clear();
            var total = 0;
            var baked = 0;
            var moved = 0;
            var copied = 0;
            var rejected = 0;
            var fromPack = 0;
            var limited = 0;

            var sb = new StringBuilder();
            sb.AppendLine("# Реальный банк голосов — что запечено и из чего");
            sb.AppendLine();
            sb.AppendLine("Файл генерируется заново менюшкой `Rezonance/Voice/Bake Real Voice Bank` на каждой");
            sb.AppendLine("запекке, править его руками смысла нет: правят таблицы выбора в");
            sb.AppendLine("`Assets/Rezonance/Editor/Tools/VNVoiceLab.cs` (`FamilyTechnique`, `DynamicRank`,");
            sb.AppendLine("`LengthRankPerArt`).");
            sb.AppendLine();
            sb.AppendLine("Пак: `" + packRoot.Replace('\\', '/') + "`");
            sb.AppendLine();

            if (!Directory.Exists(StageFolder))
            {
                Directory.CreateDirectory(StageFolder);
                VNImportSettings.EnsureAssetFolder(StageFolder);
            }

            // One count per cue, so the bar means notes rather than guesses.
            BakeProgress = progress;
            BakeDone = 0;
            BakeTotal = 0;
            foreach (var instrument in VNVoiceScore.Instruments)
            {
                if (!string.IsNullOrEmpty(onlyInstrument) && instrument != onlyInstrument) continue;
                if (string.IsNullOrEmpty(VNVoiceScore.FamilyFor(instrument))) continue;
                int windowLo, windowHi;
                VNVoiceScore.InstrumentRange(instrument, out windowLo, out windowHi);
                if (windowHi >= windowLo) BakeTotal += (windowHi - windowLo + 1) * VNVoiceScore.Articulations.Length;
            }

            foreach (var instrument in VNVoiceScore.Instruments)
            {
                if (!string.IsNullOrEmpty(onlyInstrument) && instrument != onlyInstrument) continue;
                var family = VNVoiceScore.FamilyFor(instrument);
                if (string.IsNullOrEmpty(family))
                {
                    // A family the pack does not hold is a documented state, not a mistake: RealFamilies is
                    // deliberately shorter than Instruments, the engine keeps playing those voices from the
                    // synthesised bank (VNVoiceScore.PrefixFor), and the score says why in Docs/
                    // INSTRUMENT_PALETTE_V1.md. Only an instrument the menu was pointed at by name is a problem
                    // - then somebody asked for recordings of a family that has none.
                    if (string.IsNullOrEmpty(onlyInstrument))
                    {
                        sb.AppendLine("Семья `" + instrument + "` в паке не записана — её голоса играет " +
                                      "синтезированный банк (vo_*), см. VNVoiceScore.PrefixFor.");
                        continue;
                    }
                    problems.Add(instrument + ": no real family in VNVoiceScore.RealFamilies");
                    continue;
                }
                var dir = FamilyDir(packRoot, family);
                if (string.IsNullOrEmpty(dir))
                {
                    problems.Add(instrument + ": family folder \"" + family + "\" not inside the pack");
                    continue;
                }
                var takes = ReadTakes(dir, family);
                if (takes.Count == 0)
                {
                    problems.Add(instrument + ": no allowed take in " + dir);
                    continue;
                }

                int lo, hi;
                VNVoiceScore.InstrumentRange(instrument, out lo, out hi);
                sb.AppendLine("## " + instrument + " — " + family);
                sb.AppendLine();
                sb.AppendLine("Папка `" + dir.Replace('\\', '/') + "`, допустимая техника: " +
                              string.Join(", ", Allowed(family)) + ". Окно инструмента " + lo + "…" + hi +
                              " (" + (hi - lo + 1) + " нот на артикуляцию).");
                sb.AppendLine();
                sb.AppendLine("| артикуляция | нота | мс | источник | сдвиг | пик | RMS | RMS синта / почему не запись |");
                sb.AppendLine("|---|---|---|---|---|---|---|---|");

                foreach (var art in VNVoiceScore.Articulations)
                {
                    var seconds = BlipSeconds(art);
                    var cuts = new List<float[]>();
                    var refs = new List<float[]>();
                    var midis = new List<int>();
                    var labels = new List<string>();
                    var shifts = new List<int>();
                    var groupMoved = 0;
                    var groupMissing = 0;
                    var groupRejected = 0;
                    var groupWritten = 0;
                    var groupLimited = 0;
                    var groupRows = new List<string>();
                    var groupKept = new List<bool>();

                    for (var midi = lo; midi <= hi; midi++)
                    {
                        total++;
                        BakeDone++;
                        var step = BakeProgress;
                        if (step != null) step(BakeDone, BakeTotal);
                        var synthFile = Path.Combine(bankDir,
                            VNVoiceScore.CueWith(VNVoiceScore.CuePrefix, instrument, midi, art) + ".wav");
                        float[] reference;
                        TryReadWav(synthFile, out reference);

                        var take = Pick(takes, midi, art);
                        var cut = default(float[]);
                        var shift = 0;
                        if (take != null)
                        {
                            var x = Decode(take.file, pcm, staged, problems);
                            if (x != null)
                            {
                                shift = midi - take.midi;
                                cut = CutTo(Tune(x, shift), seconds);
                            }
                        }

                        if (cut == null || cut.Length < 32)
                        {
                            // Nothing to hear for this note: keep the synthesised one under the real name, so the
                            // bank stays complete and the switch can never hand the engine a silent beat. Whether
                            // the recording that does exist is actually the note it claims is a question the group
                            // gain has to answer first - see the write loop below.
                            if (File.Exists(synthFile))
                            {
                                File.WriteAllBytes(Path.Combine(bankDir,
                                    VNVoiceScore.CueWith(VNVoiceScore.RealCuePrefix, instrument, midi, art) + ".wav"),
                                    File.ReadAllBytes(synthFile));
                                baked++;
                                groupMissing++;
                                sb.AppendLine("| " + art + " | " + MidiToNote(midi) + " (" + midi + ") | " +
                                              Math.Round(new FileInfo(synthFile).Length / 2.0 / BankRate * 1000) +
                                              " | `" + Path.GetFileName(synthFile) + "` | синт | — | — | нет такой записи |");
                            }
                            else
                            {
                                problems.Add(instrument + " " + midi + " " + art +
                                             ": neither an allowed take nor the synthesised file " + synthFile);
                            }
                            continue;
                        }

                        cuts.Add(cut);
                        refs.Add(reference);
                        midis.Add(midi);
                        labels.Add(Path.GetFileNameWithoutExtension(take.file));
                        shifts.Add(shift);
                    }

                    // Loudness of the group, once: the mean RMS of the synthesised cues this group replaces is the
                    // target, the mean RMS of the recordings is where they start, and the ratio between the two is
                    // the only factor any note gets. Per-note normalising would be a louder mistake - it erases the
                    // difference between the piano and the forte the pack actually recorded, and a voice bank whose
                    // notes are all the same loudness is a metronome with a timbre.
                    //
                    // The ceiling is a soft knee, not a reason to quiet the group. The first measurement of this
                    // bank said otherwise and cost real loudness: the pack has a couple of takes (the mandolin's
                    // E5 is one) whose attack is three times the level of its neighbours, and scaling the whole
                    // mellow group down to keep that one attack under 0.79 left it at RMS 0.037 against the
                    // synthesised 0.056 - a switch between timbres the player hears as the voices going quiet.
                    // Bending the top of a few attacks is inaudible in a 240 ms pluck; moving every voice is not.
                    var targetRms = Mean(RmsOf(refs), 0.056f);
                    var realRms = Mean(RmsOf(cuts), 0f);
                    var knee = Mathf.Clamp(PeakOf(refs) * 2.4f, 0.45f, 0.85f);
                    var gain = realRms > 1e-6f && targetRms > 1e-6f ? targetRms / realRms : 1f;

                    var sumRms = 0f;
                    var lowRms = float.MaxValue;
                    var highRms = 0f;
                    for (var i = 0; i < cuts.Count; i++)
                    {
                        var written = Level(cuts[i], gain, knee);
                        var realFile = Path.Combine(bankDir,
                            VNVoiceScore.CueWith(VNVoiceScore.RealCuePrefix, instrument, midis[i], art) + ".wav");
                        // The verdict is read off the bytes that are about to go into the bank, not off the decode:
                        // the pack records at a twentieth of full scale, so every one of its notes is "too quiet"
                        // until the group gain says otherwise, and only after the gain is the question the score
                        // asks - is this the note its name promises - the same question the player will hear.
                        var why = Reason(written, midis[i]);
                        if (why.Length > 0)
                        {
                            var back = Path.Combine(bankDir,
                                VNVoiceScore.CueWith(VNVoiceScore.CuePrefix, instrument, midis[i], art) + ".wav");
                            if (!File.Exists(back))
                            {
                                problems.Add(instrument + " " + midis[i] + " " + art + ": rejected (" + why +
                                             ") and there is no synthesised file to fall back on: " + back);
                                continue;
                            }
                            File.WriteAllBytes(realFile, File.ReadAllBytes(back));
                            baked++;
                            groupRejected++;
                            groupRows.Add("| " + art + " | " + MidiToNote(midis[i]) + " (" + midis[i] + ") | " +
                                          Math.Round(new FileInfo(back).Length / 2.0 / BankRate * 1000) + " | `" +
                                          Path.GetFileName(back) + "` | синт | — | — | " + why + " |");
                            groupKept.Add(false);
                            continue;
                        }

                        File.WriteAllBytes(realFile, WavBytes(written));
                        baked++;
                        groupWritten++;
                        if (Peak(written) > knee * 1.02f) groupLimited++;
                        if (shifts[i] != 0) groupMoved++;
                        var rms = Rms(written);
                        sumRms += rms;
                        if (rms < lowRms) lowRms = rms;
                        if (rms > highRms) highRms = rms;
                        var refRms = i < refs.Count && refs[i] != null ? Rms(refs[i]) : 0f;
                        groupRows.Add("| " + art + " | " + MidiToNote(midis[i]) + " (" + midis[i] + ") | " +
                                      (written.Length * 1000 / BankRate) + " | `" + labels[i] + "` | " +
                                      (shifts[i] == 0 ? "0" : (shifts[i] > 0 ? "+" : "") + shifts[i]) + " | " +
                                      Peak(written).ToString("0.000") + " | " + rms.ToString("0.0000") + " | " +
                                      (refRms > 1e-6f ? refRms.ToString("0.0000") : "-") + " |");
                        groupKept.Add(true);
                    }
                    for (var i = 0; i < groupRows.Count; i++)
                    {
                        // Every note that failed is printed; the ones that passed are sampled, or the report
                        // would be a thousand lines of good news.
                        if (!groupKept[i] || i == 0 || i % 8 == 0) sb.AppendLine(groupRows[i]);
                    }
                    moved += groupMoved;
                    copied += groupMissing;
                    rejected += groupRejected;
                    fromPack += groupWritten;
                    limited += groupLimited;
                    sb.AppendLine();
                    sb.AppendLine("*" + art + ": " + groupWritten + " нот из записанных (" + groupMoved +
                                  " подстроены по высоте), " + groupRejected + " отвергнуто и взято из синта, " +
                                  groupMissing + " не было в паке. Громкость группы " +
                                  (groupWritten > 0 ? (sumRms / groupWritten).ToString("0.0000") : "-") +
                                  " при цели " + targetRms.ToString("0.0000") + ", множитель " +
                                  gain.ToString("0.000") + "x, колено лимитера " + knee.ToString("0.000") +
                                  " (задели " + groupLimited + " нот), живая динамика внутри группы " +
                                  (lowRms < highRms ? lowRms.ToString("0.0000") + "…" + highRms.ToString("0.0000") : "-") +
                                  ".*");
                    sb.AppendLine();
                }
                sb.AppendLine();
            }

            // The staging folder is scratch: a few hundred mp3s nobody listens to again.
            foreach (var path in staged) AssetDatabase.DeleteAsset(path);
            StagedClips.Clear();
            PackFiles.Clear();
            RealClips.Clear();
            BakeProgress = null;

            AssetDatabase.Refresh();
            // A partial bake never overwrites the full report: the file is the Editor's evidence of what the bank
            // is made of, and half of it would read as all of it.
            if (!string.IsNullOrEmpty(reportPath) && string.IsNullOrEmpty(onlyInstrument))
            {
                var folder = Path.GetDirectoryName(reportPath);
                if (!string.IsNullOrEmpty(folder) && !Directory.Exists(folder)) Directory.CreateDirectory(folder);
                File.WriteAllText(reportPath, sb.ToString(), new UTF8Encoding(false));
            }

            var message = "real bank: wrote " + baked + " of " + total + " cues, from the pack " + fromPack +
                " (tuned " + moved + ", limited " + limited + "), synthesised fallback " + copied +
                " (absent " + (copied - rejected) + ", rejected " + rejected + "), problems " + problems.Count +
                (string.IsNullOrEmpty(onlyInstrument)
                    ? (string.IsNullOrEmpty(reportPath) ? "" : " -> " + reportPath)
                    : " (only " + onlyInstrument + ", report not rewritten)");
            VNLog.Info(LogArea, message);
            foreach (var p in problems) VNLog.Info(LogArea, "  " + p);
            return message;
        }

        /// <summary>Menu entry: the pack is the project's own SamplePack/, the report and the bank are in the project.</summary>
        [MenuItem("Rezonance/Voice/Bake Real Voice Bank")]
        public static void BakeRealBankFromMenu()
        {
            var settings = VNImportSettings.LoadOrCreate();
            var pack = RememberPack(settings);
            if (string.IsNullOrEmpty(pack))
            {
                VNLog.Info(LogArea, "bake cancelled - no sample pack folder. The bank in " + BankFolder +
                                    " keeps whatever it already has.");
                return;
            }
            var report = VNImportSettings.ToAbsolute("Docs/REAL_BANK_V1.md");
            var note = string.Empty;
            try
            {
                note = BakeRealBank(pack, report, (done, count) =>
                {
                    if (count <= 0) return;
                    EditorUtility.DisplayProgressBar("Rezonance",
                        "Baking the recorded voice bank (" + done + " of " + count + " notes decoded)",
                        Mathf.Clamp01(done / (float)count));
                }, null);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
            Debug.Log("[voicelab] " + note);
            EditorUtility.RevealInFinder(report);
        }

        // Bake progress, counted per cue because that is the unit the bar promises.
        private static int BakeDone;
        private static int BakeTotal;
        private static Action<int, int> BakeProgress;

        /// <summary>
        /// The pack keeps its families in folders named with spaces ("double bass") while the file names and the
        /// score use slugs ("double-bass"). One normalised comparison, so a folder rename in the pack is the only
        /// thing that can break a bake.
        /// </summary>
        private static string FamilyDir(string packRoot, string family)
        {
            var want = NormalizeName(family);
            var dirs = Directory.GetDirectories(packRoot);
            for (var i = 0; i < dirs.Length; i++)
            {
                if (NormalizeName(Path.GetFileName(dirs[i])) != want) continue;
                return dirs[i];
            }
            return string.Empty;
        }

        private static string NormalizeName(string name)
        {
            return (name ?? string.Empty).Trim().ToLowerInvariant().Replace(' ', '-');
        }

        private static string[] Allowed(string family)
        {
            string[] list;
            return FamilyTechnique.TryGetValue(NormalizeName(family), out list) ? list : new string[0];
        }

        /// <summary>Every take of a family whose technique the family is allowed to speak with.</summary>
        private static List<Take> ReadTakes(string dir, string family)
        {
            var list = new List<Take>();
            var allowed = Allowed(family);
            foreach (var file in Directory.GetFiles(dir, "*.mp3", SearchOption.AllDirectories))
            {
                var parts = Path.GetFileNameWithoutExtension(file).Split('_');
                if (parts.Length < 5) continue;
                var known = false;
                for (var i = 0; i < allowed.Length; i++)
                {
                    if (allowed[i] != parts[4]) continue;
                    known = true;
                    break;
                }
                if (!known) continue;
                var midi = NoteToMidi(parts[1]);
                if (midi < 0) continue;
                list.Add(new Take { file = file, midi = midi, length = parts[2], dyn = parts[3], tech = parts[4] });
            }
            return list;
        }

        /// <summary>
        /// The take one cue asks for: the exact pitch first (a note the score names is a note the instrument
        /// played, and the tables below only ever break a tie), then the dynamic the articulation wants, then the
        /// length. A pitch the family never recorded falls back to the nearest one inside MaxTuneSemitones.
        /// </summary>
        private static Take Pick(List<Take> takes, int midi, string articulation)
        {
            string[] dynOrder;
            DynamicRank.TryGetValue(articulation, out dynOrder);
            string[] lenOrder;
            LengthRankPerArt.TryGetValue(articulation, out lenOrder);

            var best = default(Take);
            var bestScore = long.MaxValue;
            for (var i = 0; i < takes.Count; i++)
            {
                var t = takes[i];
                var away = Math.Abs(t.midi - midi);
                if (away > MaxTuneSemitones) continue;
                var score = away * 100000L + Rank(dynOrder, t.dyn) * 100L + Rank(lenOrder, t.length);
                if (score >= bestScore) continue;
                bestScore = score;
                best = t;
            }
            return best;
        }

        private static long Rank(string[] order, string value)
        {
            if (order == null || string.IsNullOrEmpty(value)) return 90L;
            for (var i = 0; i < order.Length; i++)
            {
                if (order[i] == value) return i;
            }
            return 90L;
        }

        private static readonly Dictionary<string, AudioClip> StagedClips =
            new Dictionary<string, AudioClip>(StringComparer.Ordinal);

        /// <summary>
        /// Decoded mono of one pack file, at the bank's rate. The pack is mp3, so only the engine can read it;
        /// the copy is staged inside Assets, imported decompressed and mono, and deleted again by the bake.
        /// </summary>
        private static float[] Decode(string source, Dictionary<AudioClip, float[]> pcm,
                                      List<string> staged, List<string> problems)
        {
            AudioClip clip;
            if (StagedClips.TryGetValue(source, out clip) && clip != null) return Pcm(clip, pcm);

            var name = Path.GetFileName(source);
            foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '-');
            var path = StageFolder + "/rb_" + name;
            if (!File.Exists(path) || new FileInfo(path).Length != new FileInfo(source).Length)
            {
                File.Copy(source, path, true);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            }
            ConfigureImporter(path);
            clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            if (clip == null)
            {
                problems.Add("did not import: " + source);
                StagedClips[source] = null;
                return null;
            }
            if (!staged.Contains(path)) staged.Add(path);
            StagedClips[source] = clip;
            return Pcm(clip, pcm);
        }

        /// <summary>
        /// Tape pitch: reading the buffer faster raises the note and shortens it, which is the same two things a
        /// resample does, so a tuned take costs nothing the bank was not already paying. Folding is prevented by
        /// a short moving average before the read when the tape runs fast; at unison the buffer passes untouched.
        /// </summary>
        private static float[] Tune(float[] src, int semitones)
        {
            if (src == null || src.Length < 32 || semitones == 0) return src;
            var speed = Math.Pow(2.0, semitones / 12.0);
            var pre = src;
            if (speed > 1.02)
            {
                var taps = (int)Math.Round(speed);
                if (taps > 1)
                {
                    pre = new float[src.Length];
                    for (var i = 0; i < src.Length; i++)
                    {
                        var s = 0f;
                        for (var k = 0; k < taps; k++) s += src[Math.Min(src.Length - 1, i + k)];
                        pre[i] = s / taps;
                    }
                }
            }
            var n = (int)(pre.Length / speed);
            if (n < 8) return pre;
            var y = new float[n];
            for (var i = 0; i < n; i++)
            {
                var s = i * speed;
                var i0 = Math.Min((int)s, pre.Length - 1);
                var i1 = Math.Min(pre.Length - 1, i0 + 1);
                y[i] = pre[i0] + (pre[i1] - pre[i0]) * (float)(s - (int)s);
            }
            return y;
        }

        /// <summary>
        /// One articulation out of one take: from the moment the note is actually plucked to the length the
        /// synthesised bank uses, in over three milliseconds and out over the last quarter so neither cut clicks.
        /// <para>
        /// The start is searched backwards from the loudest window and is not the onsetMs of Metrics: that
        /// marker is a forward scan for the first window above a tenth of the loudest, and the pack is recorded
        /// with air in front of the note. The measured example is mandolin_E4, two seconds of which begin with
        /// 200 ms of breath at rms 0.006 against a pluck at 0.048 - so the tenth (0.0048) is crossed by the
        /// breath, onsetMs reports half a millisecond, and a cut from there is a clip of nothing but room: the
        /// whole first pilot bake was silent-looking for exactly this reason.
        /// </para>
        /// </summary>
        private static float[] CutTo(float[] x, float seconds)
        {
            if (x == null || x.Length < 32) return null;
            var at = NoteStart(x);
            if (at >= x.Length / 2) at = 0;
            var take = Math.Min((int)(seconds * BankRate), x.Length - at);
            if (take < 32)
            {
                at = 0;
                take = Math.Min((int)(seconds * BankRate), x.Length);
            }
            if (take < 32) return null;
            var y = new float[take];
            Array.Copy(x, at, y, 0, take);
            var inFade = Math.Min(take / 4, (int)(0.003f * BankRate) + 1);
            for (var i = 0; i < inFade; i++)
            {
                y[i] *= (float)(0.5 - 0.5 * Math.Cos(Math.PI * i / inFade));
            }
            var fade = Math.Max(16, (int)(take * 0.25f));
            if (fade > take) fade = take;
            for (var i = 0; i < fade; i++)
            {
                y[take - fade + i] *= (float)(0.5 - 0.5 * Math.Cos(Math.PI * i / fade));
            }
            return y;
        }

        /// <summary>
        /// Where the pluck is: the loudest five millisecond window of the file, walked back to the last window
        /// under a quarter of it, plus one window of lead so the attack keeps its front edge. Walking back from
        /// the loudest window instead of forward from the first one is what makes this work on a recording that
        /// leads with breath - a threshold alone cannot separate 0.006 of air from 0.005 of a quiet note, but the
        /// distance from the note's own loudest moment can.
        /// </summary>
        private static int NoteStart(float[] x)
        {
            var win = Math.Max(16, (int)(BankRate * 0.005f));
            var windows = x.Length / win;
            if (windows < 8) return 0;
            var peakLevel = 0f;
            var peakWindow = 0;
            for (var w = 0; w < windows; w++)
            {
                var s = 0f;
                for (var i = 0; i < win; i++) { var v = x[w * win + i]; s += v * v; }
                var r = (float)Math.Sqrt(s / win);
                if (r <= peakLevel) continue;
                peakLevel = r;
                peakWindow = w;
            }
            if (peakLevel <= 1e-6f) return 0;
            var floor = peakLevel * 0.25f;
            var at = peakWindow;
            while (at > 0)
            {
                var s = 0f;
                for (var i = 0; i < win; i++) { var v = x[(at - 1) * win + i]; s += v * v; }
                if ((float)Math.Sqrt(s / win) < floor) break;
                at--;
            }
            var lead = Math.Min(2, peakWindow - at);
            return Math.Min(x.Length - 1, (at + lead) * win);
        }
        /// <summary>
        /// Why this clip cannot be the note its cue names. The score is built out of pitches - an emotion is a
        /// degree of a scale - so a take that does not sing its own note is worse than the synthesised file it
        /// replaces, and the bake has to notice that by itself rather than leave it to a listener. Two rules
        /// follow from the measurements of this pack. The test runs on the bytes about to be written, not on the
        /// raw decode: the pack records at a twentieth of full scale, so an absolute level threshold on the
        /// decode would reject every note in it for being quiet, which is not the same mistake as being silent.
        /// And the comparison is the one vn_voice_check.cjs repeats afterwards, so a clip the checker would call
        /// wrong never reaches the bank in the first place.
        /// </summary>
        private static string Reason(float[] cut, int midi)
        {
            if (cut == null || cut.Length < 32) return "обрезок слишком короткий";
            var p = Peak(cut);
            if (p < 0.02f) return "тише шороха (пик " + p.ToString("0.000") + ")";
            var hz = 440.0 * Math.Pow(2.0, (midi - 69) / 12.0);
            var self = PeriodicityAt(cut, hz);
            if (self < 0f) return "октава ноты длиннее клипа";
            if (self < 0.45f) return "нота не читается (саподобие " + self.ToString("0.00") + ")";
            var rival = 0f;
            for (var d = -4; d <= 4; d++)
            {
                if (d == 0 || Math.Abs(d) < 3) continue;
                var v = PeriodicityAt(cut, hz * Math.Pow(2.0, d / 12.0));
                if (v > rival) rival = v;
            }
            if (rival > self * 1.08f) return "клип поёт не свою ноту";
            return string.Empty;
        }

        /// <summary>
        /// Normalised self-similarity of a buffer at one frequency: negative means the window cannot hold the
        /// period at all, which is not the same answer as "the note is not in there".
        /// </summary>
        private static float PeriodicityAt(float[] x, double hz)
        {
            if (x == null || hz <= 0.0) return -1f;
            var lag = (int)Math.Round(BankRate / hz);
            if (lag < 2 || lag * 2 >= x.Length) return -1f;
            var w = Math.Min(x.Length - lag, (int)(BankRate * 0.11));
            if (w < 16) return -1f;
            var num = 0.0;
            var da = 0.0;
            var db = 0.0;
            for (var i = 0; i < w; i++)
            {
                var a = x[i];
                var b = x[i + lag];
                num += a * b;
                da += a * a;
                db += b * b;
            }
            var den = Math.Sqrt(da * db);
            return den > 0.0 ? (float)(num / den) : 0f;
        }

        private static List<float> RmsOf(List<float[]> buffers)
        {
            var list = new List<float>();
            for (var i = 0; i < buffers.Count; i++)
            {
                if (buffers[i] == null) continue;
                var r = Rms(buffers[i]);
                if (r > 1e-6f) list.Add(r);
            }
            return list;
        }

        private static float Mean(List<float> values, float whenEmpty)
        {
            if (values == null || values.Count == 0) return whenEmpty;
            var s = 0f;
            for (var i = 0; i < values.Count; i++) s += values[i];
            return s / values.Count;
        }

        /// <summary>
        /// Applies the group factor to one note and bends only what passes the knee. The factor itself is
        /// computed once per articulation by the caller and is deliberately shared: peak matching is not a
        /// loudness match, and a real note cut from its attack is denser than a synthesised pluck, so levelling
        /// per note by peak would make the recorded bank several times louder than every other voice in the mix.
        /// Above the knee the curve is tanh, which is what a limiter does: the waveform keeps its shape, the
        /// peaks stop rising, and nothing reaches hard clipping at 0.999.
        /// </summary>
        private static float[] Level(float[] x, float gain, float knee)
        {
            var y = new float[x.Length];
            if (x.Length == 0) return y;
            var limit = 0.98f;
            var span = limit - knee;
            for (var i = 0; i < x.Length; i++)
            {
                var v = x[i] * gain;
                if (span > 0.01f && Math.Abs(v) > knee)
                {
                    var over = (Math.Abs(v) - knee) / span;
                    var bent = knee + span * (float)Math.Tanh(over);
                    v = v >= 0f ? bent : -bent;
                }
                y[i] = v > 0.999f ? 0.999f : v < -0.999f ? -0.999f : v;
            }
            return y;
        }

        /// <summary>The reference peak of a group: the first synthesised cue that has one.</summary>
        private static float PeakOf(List<float[]> references)
        {
            for (var i = 0; i < references.Count; i++)
            {
                if (references[i] == null) continue;
                var p = Peak(references[i]);
                if (p > 1e-5f) return p;
            }
            return 0.33f;
        }

        private static float Peak(float[] x)
        {
            var p = 0f;
            if (x == null) return 0f;
            for (var i = 0; i < x.Length; i++)
            {
                var a = Math.Abs(x[i]);
                if (a > p) p = a;
            }
            return p;
        }

        private static float Rms(float[] x)
        {
            if (x == null || x.Length == 0) return 0f;
            var e = 0f;
            for (var i = 0; i < x.Length; i++) e += x[i] * x[i];
            return (float)Math.Sqrt(e / x.Length);
        }

        /// <summary>
        /// 16 bit mono wav of a bank file, read back for the loudness reference. Anything the header does not
        /// claim to be is refused rather than guessed at, because a wrong guess here silently changes every
        /// level in the bank.
        /// </summary>
        private static bool TryReadWav(string path, out float[] x)
        {
            x = null;
            try
            {
                if (!File.Exists(path)) return false;
                var b = File.ReadAllBytes(path);
                if (b.Length < 44) return false;
                if (b[0] != (byte)'R' || b[8] != (byte)'W' || b[9] != (byte)'A' || b[10] != (byte)'V' || b[11] != (byte)'E') return false;
                var channels = b[22] | (b[23] << 8);
                var bits = b[34] | (b[35] << 8);
                if (bits != 16) return false;
                var per = channels < 1 ? 1 : channels;
                var n = (b.Length - 44) / (2 * per);
                x = new float[Math.Max(0, n)];
                for (var i = 0; i < x.Length; i++)
                {
                    var s = 0f;
                    for (var c = 0; c < per; c++) s += (short)(b[44 + (i * per + c) * 2] | (b[45 + (i * per + c) * 2] << 8));
                    x[i] = s / per / 32768f;
                }
                return true;
            }
            catch (Exception e)
            {
                VNLog.Warn(LogArea, "wav read failed " + path + ": " + e.Message);
                return false;
            }
        }

        private static byte[] WavBytes(float[] x)
        {
            var bytes = new byte[44 + x.Length * 2];
            WriteAscii(bytes, 0, "RIFF");
            WriteInt(bytes, 4, 36 + x.Length * 2);
            WriteAscii(bytes, 8, "WAVE");
            WriteAscii(bytes, 12, "fmt ");
            WriteInt(bytes, 16, 16);
            WriteShort(bytes, 20, 1);
            WriteShort(bytes, 22, 1);
            WriteInt(bytes, 24, BankRate);
            WriteInt(bytes, 28, BankRate * 2);
            WriteShort(bytes, 32, 2);
            WriteShort(bytes, 34, 16);
            WriteAscii(bytes, 36, "data");
            WriteInt(bytes, 40, x.Length * 2);
            for (var i = 0; i < x.Length; i++)
            {
                var v = x[i];
                if (v > 1f) v = 1f;
                if (v < -1f) v = -1f;
                WriteShort(bytes, 44 + i * 2, (short)(v * 32767f));
            }
            return bytes;
        }
    }
}
