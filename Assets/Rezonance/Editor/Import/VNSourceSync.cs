// REZONANCE VN EDITOR - the project keeps its own inputs.
// The Unity project used to read the act straight off the author's desk folder, which meant the desk was part of
// the build. It is not: the source markdown now lives in Source/, the staging document in Docs/ and the offline
// contour in Tools/, all of them next to Assets/ and all of them addressed from the project root. This file owns
// the two things that make the arrangement hold: the one-way copy from the desk into Source/, and the check that
// fails the moment anything reaches outside again.
//
//   Rezonance/Sync Act Source From Authoring Folder   - desk -> Source/, one way, reports what moved
//   Rezonance/Check Project Independence              - writes Reports/vn_independence.md
//
// Reaching outside is not forbidden everywhere: the sample pack for the voice lab and the authoring folder are
// per-machine conveniences, and both are resolved through settings fields with a clean "not here" answer. What
// must never point at a desk is anything the import, the build or the running game reads.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using Rezonance.VN.Core;

namespace Rezonance.VN.Import
{
    /// <summary>Copies the act source into the project and guards the project against outside paths.</summary>
    public static class VNSourceSync
    {
        const string LogArea = "import";

        /// <summary>Report of the last sync.</summary>
        public const string SyncReportName = "vn_source_sync.md";

        /// <summary>Report of the last independence check.</summary>
        public const string IndependenceReportName = "vn_independence.md";

        /// <summary>Anything inside a user profile - spelled with a drive letter or as a posix home path.</summary>
        static readonly Regex ExternalPath = new Regex(
            @"[A-Za-z]:[/\\]+(?:Users|Home|Documents)[/\\]|[/\\](?:Users|home)[/\\][^/\\:*?""<>|]+[/\\]",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>The sourceSha the imported act was built from.</summary>
        static readonly Regex ImportedSourceSha = new Regex(
            "\"sourceSha\"\\s*:\\s*\"([0-9a-fA-F]{0,64})\"", RegexOptions.Compiled);

        // ------------------------------------------------------------------ menus

        /// <summary>Rezonance/Sync Act Source From Authoring Folder - refresh Source/ from the desk.</summary>
        [MenuItem("Rezonance/Sync Act Source From Authoring Folder")]
        public static void MenuSync()
        {
            var settings = VNImportSettings.LoadOrCreate();
            var result = Sync(settings, true);
            var path = ReportPath(settings, SyncReportName);
            WriteReport(path, result.Markdown);
            VNLog.Info(LogArea, result.Summary + (path.Length > 0 ? "\nreport: " + path : string.Empty));
            if (result.Changed)
                VNLog.Warn(LogArea, "Source refreshed - rebuild with Rezonance/Import Act I Markdown, then re-run the contour.");
            if (!string.IsNullOrEmpty(path)) EditorUtility.RevealInFinder(path);
        }

        /// <summary>Rezonance/Check Project Independence - what, if anything, still lives outside the project.</summary>
        [MenuItem("Rezonance/Check Project Independence")]
        public static void MenuCheck()
        {
            var settings = VNImportSettings.LoadOrCreate();
            var text = IndependenceReport(settings);
            var path = ReportPath(settings, IndependenceReportName);
            WriteReport(path, text);
            var findings = Findings(settings);
            VNLog.Info(LogArea, "Independence: " + findings.Count + " finding(s) of " + CountSources() + " sources scanned" +
                                (path.Length > 0 ? "\nreport: " + path : string.Empty));
            if (!string.IsNullOrEmpty(path)) EditorUtility.RevealInFinder(path);
        }

        // ------------------------------------------------------------------ sync

        /// <summary>File name of the act source the project reads, whatever folder it is written in.</summary>
        public static string WantedSourceName(VNImportSettings settings)
        {
            var wanted = settings == null ? string.Empty : Path.GetFileName(VNImportSettings.ToProjectRelative(settings.sourcePath));
            return string.IsNullOrEmpty(wanted) ? Path.GetFileName(VNImportSettings.DefaultSourcePath) : wanted;
        }

        /// <summary>
        /// The desk copy of the act source, or empty when there is no desk on this machine. Never creates a path
        /// that does not exist as an answer: callers test for the empty string instead of guessing.
        /// </summary>
        public static string DeskSourcePath(VNImportSettings settings)
        {
            var desk = ResolveAuthoringFolder(settings, false);
            if (string.IsNullOrEmpty(desk)) return string.Empty;
            var full = Path.Combine(desk, WantedSourceName(settings)).Replace('\\', '/');
            return File.Exists(full) ? full : string.Empty;
        }

        /// <summary>sha256 of a file, or empty when it is not there. Lets the tests compare copies without writing.</summary>
        public static string Sha256OrNull(string path)
        {
            try { return string.IsNullOrEmpty(path) || !File.Exists(path) ? string.Empty : Sha256File(path); }
            catch { return string.Empty; }
        }

        /// <summary>Outcome of one desk -> Source/ pass.</summary>
        public sealed class SyncResult
        {
            public bool Changed;
            public string Summary = string.Empty;
            public readonly List<string> Notes = new List<string>();
            public string Markdown = string.Empty;
        }

        /// <summary>
        /// Copies the file the settings point at out of the authoring folder and into Source/. One way only: the
        /// desk copy is never written to, so a mistaken run cannot damage the text the Editor is still editing.
        /// </summary>
        public static SyncResult Sync(VNImportSettings settings, bool askForFolder)
        {
            var result = new SyncResult();
            var desk = ResolveAuthoringFolder(settings, askForFolder);
            if (string.IsNullOrEmpty(desk))
            {
                result.Summary = "no authoring folder - nothing synced";
                result.Notes.Add("Set VNImportSettings/Authoring folder, or pick the folder when the menu asks.");
                result.Markdown = Report(settings, result);
                return result;
            }

            var wanted = WantedSourceName(settings);
            var target = VNImportSettings.ToAbsolute(VNImportSettings.ParentFolder(VNImportSettings.DefaultSourcePath) + "/" + wanted);
            var source = DeskSourcePath(settings);
            result.Notes.Add("authoring folder: " + desk);
            result.Notes.Add("wanted file: " + wanted);

            if (string.IsNullOrEmpty(source) || !File.Exists(source))
            {
                var candidates = Directory.Exists(desk)
                    ? Directory.GetFiles(desk, "Resonance_ACT_1_Readable_V*.md").OrderBy(f => f, StringComparer.Ordinal).ToList()
                    : new List<string>();
                result.Notes.Add(source + " is not on the desk");
                if (candidates.Count > 0)
                {
                    result.Notes.Add("candidates in that folder (change sourcePath in the settings asset to switch versions, the tool will not guess):");
                    foreach (var c in candidates) result.Notes.Add("  " + Path.GetFileName(c));
                }
                result.Summary = "nothing synced - " + wanted + " not found in the authoring folder";
                result.Markdown = Report(settings, result);
                return result;
            }

            var sourceSha = Sha256File(source);
            var localSha = File.Exists(target) ? Sha256File(target) : string.Empty;
            if (localSha == sourceSha)
            {
                result.Notes.Add("Source/" + wanted + " already matches the desk copy (sha " + Short(sourceSha) + ")");
                result.Summary = wanted + " already in step";
                result.Markdown = Report(settings, result);
                return result;
            }

            var folder = Path.GetDirectoryName(target);
            if (!string.IsNullOrEmpty(folder) && !Directory.Exists(folder)) Directory.CreateDirectory(folder);
            File.Copy(source, target, true);
            AssetDatabase.Refresh();

            result.Changed = true;
            result.Notes.Add("copied " + new FileInfo(target).Length + " bytes -> " +
                             VNImportSettings.ToProjectRelative(target));
            result.Notes.Add("desk sha " + Short(sourceSha) + (string.IsNullOrEmpty(localSha) ? ", project had no copy" : " replaced " + Short(localSha)));

            var imported = ImportedSha(settings);
            if (string.IsNullOrEmpty(imported))
                result.Notes.Add("no imported act to compare against - run Rezonance/Import Act I Markdown");
            else if (imported == sourceSha)
                result.Notes.Add("the act in Resources was built from this exact text, no rebuild needed");
            else
            {
                result.Notes.Add("the act in Resources was built from " + Short(imported) + " - rebuild with Rezonance/Import Act I Markdown");
                result.Summary = wanted + " refreshed, rebuild required";
                result.Markdown = Report(settings, result);
                return result;
            }

            result.Summary = wanted + " refreshed" + (string.IsNullOrEmpty(imported) ? ", nothing imported yet" : ", already in step with the built act");
            result.Markdown = Report(settings, result);
            return result;
        }

        /// <summary>
        /// The desk folder: the settings field when it is filled, otherwise the conventional Desktop folder if this
        /// machine has one. Empty means "no desk here", which is a normal state for a project on another machine.
        /// </summary>
        public static string ResolveAuthoringFolder(VNImportSettings settings, bool ask)
        {
            if (settings != null && !string.IsNullOrEmpty(settings.authoringFolder) &&
                Directory.Exists(settings.authoringFolder))
                return settings.authoringFolder.Replace('\\', '/');

            var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            if (!string.IsNullOrEmpty(desktop))
            {
                var guess = Path.Combine(desktop, AuthoringFolderName).Replace('\\', '/');
                if (Directory.Exists(guess)) return guess;
            }

            if (!ask || !EditorUtility.DisplayDialog("Rezonance",
                    "The authoring folder was not found. Pick it, or cancel to leave Source/ untouched - the project " +
                    "builds without it.", "Pick folder", "Cancel"))
                return string.Empty;

            var picked = EditorUtility.OpenFolderPanel("Authoring folder", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), string.Empty);
            if (string.IsNullOrEmpty(picked)) return string.Empty;
            settings.authoringFolder = picked.Replace('\\', '/');
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();
            return settings.authoringFolder;
        }

        /// <summary>Name of the desk folder on this project's machine, used only as a guess.</summary>
        public const string AuthoringFolderName = "РЕЗОНАНС";

        // ------------------------------------------------------------------ independence

        /// <summary>Every finding that says the project reaches outside itself.</summary>
        public static List<string> Findings(VNImportSettings settings)
        {
            var list = new List<string>();
            if (settings == null) settings = VNImportSettings.LoadOrCreate();
            list.AddRange(CodeFindings());
            list.AddRange(InputFindings(settings));
            return list;
        }

        /// <summary>
        /// Sources of truth have no business naming a user folder. Only .cs files are read: the per-machine
        /// settings fields (authoring folder, sample pack) are data the owner of the machine fills in, and the
        /// offline contour addresses the project from its own folder.
        /// </summary>
        public static List<string> CodeFindings()
        {
            var list = new List<string>();
            var root = VNImportSettings.ToAbsolute("Assets/Rezonance");
            if (!Directory.Exists(root))
            {
                list.Add("no sources under " + root);
                return list;
            }

            foreach (var file in Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal))
            {
                string[] lines;
                try { lines = File.ReadAllLines(file); }
                catch { continue; }
                for (var i = 0; i < lines.Length; i++)
                {
                    var m = ExternalPath.Match(lines[i]);
                    if (!m.Success) continue;
                    list.Add(VNImportSettings.ToProjectRelative(file).Replace('\\', '/') + ":" +
                             (i + 1).ToString(CultureInfo.InvariantCulture) + " " + lines[i].Trim());
                }
            }
            return list;
        }

        /// <summary>The inputs the pipeline reads, and whether each of them is inside the project.</summary>
        public static List<string> InputFindings(VNImportSettings settings)
        {
            var list = new List<string>();

            var relative = settings.sourcePath == null ? string.Empty : settings.sourcePath.Replace('\\', '/').Trim();
            if (relative.Length == 0)
                list.Add("sourcePath is empty - the importer has nothing to read");
            else if (Path.IsPathRooted(relative))
                list.Add("sourcePath is an absolute path (" + relative + ") - point it at the copy inside the project, Source/<file>.md");
            else if (!VNImportSettings.IsInsideProject(relative))
                list.Add("sourcePath leaves the project: " + relative);
            else if (!File.Exists(VNImportSettings.ToAbsolute(relative)))
                list.Add("sourcePath does not exist: " + relative + " - run Rezonance/Sync Act Source From Authoring Folder");

            foreach (var pair in new[]
                     {
                         new KeyValuePair<string, string>(VNImportSettings.DefaultSourcePath, "act source"),
                         new KeyValuePair<string, string>("Docs/Resonance_ACT_1_UNITY_V1.json", "staging document"),
                         new KeyValuePair<string, string>("Docs/_smoke_emotion_expect.tsv", "smoke expectations"),
                         new KeyValuePair<string, string>("Tools/paths.cjs", "offline contour"),
                     })
            {
                if (!File.Exists(VNImportSettings.ToAbsolute(pair.Key)))
                    list.Add(pair.Value + " is missing from the project: " + pair.Key);
            }

            return list;
        }

        /// <summary>Markdown for Reports/vn_independence.md: the answer plus the evidence behind it.</summary>
        public static string IndependenceReport(VNImportSettings settings)
        {
            var sb = new StringBuilder();
            sb.Append("# REZONANCE - project independence\r\n\r\n");
            sb.Append("- run at (UTC): ").Append(DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append("\r\n");
            sb.Append("- project root: ").Append(VNImportSettings.ProjectRoot).Append("\r\n\r\n");

            var findings = Findings(settings);
            sb.Append("## Verdict\r\n\r\n").Append(findings.Count == 0
                ? "PASS - the project reads nothing outside itself.\r\n"
                : "FAIL - " + findings.Count + " finding(s):\r\n\r\n");
            foreach (var f in findings) sb.Append("- ").Append(f).Append("\r\n");

            sb.Append("\r\n## What the project carries\r\n\r\n");
            foreach (var entry in Inputs(settings)) sb.Append("- ").Append(entry).Append("\r\n");

            sb.Append("\r\n## Allowed reach outside\r\n\r\n");
            sb.Append("- authoring folder: ")
              .Append(string.IsNullOrEmpty(settings.authoringFolder) ? "(unset)" : settings.authoringFolder)
              .Append(" (sync menu only)\r\n");
            sb.Append("- sample pack override: ")
              .Append(string.IsNullOrEmpty(settings.samplePackFolder)
                          ? "(unset) - the voice lab bakes from SamplePack/ inside the project (voice lab only)"
                          : settings.samplePackFolder + " (voice lab only, and the copy inside the project still wins "
                            + "while it holds every family)")
              .Append("\r\n");
            sb.Append("- Windows font folder (TMP font generator) and the Unity editor install (compile check) are machine facts, not project inputs.\r\n");
            sb.Append("- with the authoring folder unset, the sync menu guesses the desk folder on the desktop and stops if it is not there. ")
              .Append("Nothing else - not the import, not the build, not the running game - looks outside the project.\r\n");
            sb.Append("\r\n## Sources scanned\r\n\r\n- ").Append(CountSources()).Append(" .cs files under Assets/Rezonance\r\n");
            return sb.ToString();
        }

        static List<string> Inputs(VNImportSettings settings)
        {
            var list = new List<string>();
            foreach (var pair in new[]
                     {
                         new KeyValuePair<string, string>(settings.sourcePath, "act source"),
                         new KeyValuePair<string, string>("Docs/Resonance_ACT_1_UNITY_V1.json", "staging document"),
                         new KeyValuePair<string, string>("Docs/_smoke_emotion_expect.tsv", "smoke expectations"),
                         new KeyValuePair<string, string>("Docs/ART_GAP_V2.md", "art estimate"),
                         new KeyValuePair<string, string>("Tools/paths.cjs", "offline contour root"),
                         new KeyValuePair<string, string>("Assets/Rezonance/Resources/Rezonance/data/act1.json", "imported act"),
                         new KeyValuePair<string, string>("Assets/Rezonance/Resources/Rezonance/audio/voice", "voice bank"),
                         new KeyValuePair<string, string>(VNImportSettings.DefaultSamplePackPath, "sample pack for the bake"),
                     })
            {
                if (string.IsNullOrEmpty(pair.Key)) { list.Add(pair.Value + ": (unset)"); continue; }
                var full = VNImportSettings.ToAbsolute(pair.Key);
                var exists = File.Exists(full) || Directory.Exists(full);
                var size = 0L;
                if (File.Exists(full)) size = new FileInfo(full).Length;
                else if (Directory.Exists(full))
                    size = Directory.GetFiles(full, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length);
                list.Add((exists ? "ok " : "MISSING ") + pair.Value + ": " + pair.Key +
                         (size > 0 ? " (" + (size / 1024L).ToString(CultureInfo.InvariantCulture) + " KiB)" : string.Empty));
            }
            return list;
        }

        static int CountSources()
        {
            var root = VNImportSettings.ToAbsolute("Assets/Rezonance");
            return Directory.Exists(root) ? Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories).Length : 0;
        }

        // ------------------------------------------------------------------ helpers

        /// <summary>sourceSha recorded in the imported act, or empty when nothing is imported yet.</summary>
        public static string ImportedSha(VNImportSettings settings)
        {
            try
            {
                var full = VNImportSettings.ToAbsolute(settings.DataJsonPath);
                if (!File.Exists(full)) return string.Empty;
                var m = ImportedSourceSha.Match(File.ReadAllText(full, Encoding.UTF8));
                return m.Success ? m.Groups[1].Value : string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }

        static string Report(VNImportSettings settings, SyncResult result)
        {
            var sb = new StringBuilder();
            sb.Append("# REZONANCE - act source sync\r\n\r\n");
            sb.Append("- run at (UTC): ").Append(DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append("\r\n");
            sb.Append("- source in the project: ").Append(settings.sourcePath).Append("\r\n\r\n");
            sb.Append("## Result\r\n\r\n").Append(result.Summary).Append("\r\n\r\n## Notes\r\n\r\n");
            foreach (var n in result.Notes) sb.Append("- ").Append(n).Append("\r\n");
            return sb.ToString();
        }

        static string ReportPath(VNImportSettings settings, string name)
        {
            try { return VNImportSettings.ToAbsolute(settings.reportsFolder + "/" + name); }
            catch { return string.Empty; }
        }

        static void WriteReport(string path, string text)
        {
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                var folder = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(folder) && !Directory.Exists(folder)) Directory.CreateDirectory(folder);
                File.WriteAllText(path, text, new UTF8Encoding(false));
            }
            catch (Exception e)
            {
                VNLog.Warn(LogArea, "report not written to " + path + ": " + e.Message);
            }
        }

        static string Sha256File(string path)
        {
            using (var stream = File.OpenRead(path))
            using (var sha = SHA256.Create())
            {
                var bytes = sha.ComputeHash(stream);
                var sb = new StringBuilder(bytes.Length * 2);
                for (var i = 0; i < bytes.Length; i++) sb.Append(bytes[i].ToString("x2", CultureInfo.InvariantCulture));
                return sb.ToString();
            }
        }

        static string Short(string sha)
        {
            return string.IsNullOrEmpty(sha) ? "-" : sha.Substring(0, Math.Min(12, sha.Length));
        }
    }
}
