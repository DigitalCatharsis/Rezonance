using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Resonance.Scenario.EditorTools
{
    public static class ScenarioImporter
    {
        const string ProjectScenarioRoot = "Assets/Rezonance";
        const string ResourcesTarget = "Assets/Rezonance/Resources/Rezonance/scenario";
        // Candidate SC settings files, in priority order. The first existing one wins; the old
        // G:/Resonanse path is kept only as a legacy fallback (the current SC lives under E:/Study).
        static readonly string[] SettingsCandidates =
        {
            @"E:/Study/C#/ScenarioConverter/ScenarioConverter/bin/Debug/net9.0-windows/settings.json",
            @"G:/Resonanse/ScenarioConverter/settings.json",
        };

        [MenuItem("Rezonance/Scenario/Import Converter Output")]
        public static void MenuImport()
        {
            string outputDir = EditorPrefs.GetString("Rezonance.ScenarioOutputDir", null);
            if (string.IsNullOrEmpty(outputDir)) outputDir = ReadOutputDirFromSettings();
            if (string.IsNullOrEmpty(outputDir) || !Directory.Exists(outputDir))
            {
                outputDir = EditorUtility.OpenFolderPanel("Папка с выводом ScenarioConverter (Output)", outputDir ?? "", "");
                if (string.IsNullOrEmpty(outputDir)) return;
            }
            EditorPrefs.SetString("Rezonance.ScenarioOutputDir", outputDir);
            Import(outputDir);
            EditorUtility.DisplayDialog("Scenario import",
                $"Сценарий и ресурсы импортированы в\n{ResourcesTarget}", "OK");
        }

        public static string ReadOutputDirFromSettings()
        {
            foreach (var settings in SettingsCandidates)
                if (File.Exists(settings))
                {
                    string dir = ExtractJsonString(File.ReadAllText(settings), "LastOutputDirectory");
                    if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) return dir;
                }
            return null;
        }

        static string ExtractJsonString(string json, string key)
        {
            int ki = json.IndexOf("\"" + key + "\"", System.StringComparison.Ordinal);
            if (ki < 0) return null;
            int colon = json.IndexOf(':', ki);
            int q1 = json.IndexOf('"', colon);
            int q2 = json.IndexOf('"', q1 + 1);
            if (q1 < 0 || q2 < 0) return null;
            return json.Substring(q1 + 1, q2 - q1 - 1).Replace("\\\\", "/").Replace("\\", "/");
        }

        public static void Import(string outputDir)
        {
            Import(outputDir, true);
        }

        /// <summary>Copy converter output into Resources/scenario. interactive=false for scripted
        /// (MCP/batch) runs — no modal dialogs. The tiny CharacterCatalog.json next to the exe is a
        /// GUI stub; the real catalog lives in Resources/scenario/Data and must not be shadowed.</summary>
        public static int Import(string outputDir, bool interactive)
        {
            int copied = 0;
            Directory.CreateDirectory(ResourcesTarget);

            foreach (var file in Directory.GetFiles(outputDir, "*.json"))
            {
                string name = Path.GetFileNameWithoutExtension(file);
                if (name.EndsWith("_VALIDATION")) continue;
                if (name == "CharacterCatalog") continue;
                // converter output dir may also contain the profile JSON — only scenario/registry belong in Resources
                string body = File.ReadAllText(file);
                if (!name.EndsWith("_RESOURCE_REGISTRY") && !body.Contains("\"content\"")) continue;
                var dest = Path.Combine(ResourcesTarget, Path.GetFileName(file));
                File.Copy(file, dest, true);
                Debug.Log("[ScenarioImporter] " + Path.GetFileName(file) + " sha256=" + Sha256Prefix(dest));
                copied++;
            }

            copied += CopyTree(Path.Combine(ProjectScenarioRoot, "Placeholders"),
                               Path.Combine(ResourcesTarget, "Placeholders"), ".png", ".wav");
            copied += CopyFiles(Path.Combine(ProjectScenarioRoot, "Characters"),
                               Path.Combine(ResourcesTarget, "Characters"), ".png");

            AssetDatabase.Refresh();
            Debug.Log($"[ScenarioImporter] imported {copied} files from {outputDir}");
            if (interactive)
                EditorUtility.DisplayDialog("Scenario import",
                    $"Сценарий и ресурсы импортированы в\n{ResourcesTarget}\nФайлов: {copied}", "OK");
            return copied;
        }

        static string Sha256Prefix(string path)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
            using (var fs = File.OpenRead(path))
            {
                var h = sha.ComputeHash(fs);
                var sb = new System.Text.StringBuilder();
                for (int i = 0; i < 8; i++) sb.Append(h[i].ToString("x2"));
                return sb.ToString();
            }
        }

        static int CopyTree(string sourceDir, string targetDir, params string[] extensions)
        {
            if (!Directory.Exists(sourceDir)) return 0;
            int count = 0;
            Directory.CreateDirectory(targetDir);
            foreach (var file in Directory.GetFiles(sourceDir))
            {
                if (!Matches(file, extensions)) continue;
                if (file.EndsWith(".meta")) continue;
                File.Copy(file, Path.Combine(targetDir, Path.GetFileName(file)), true);
                count++;
            }
            foreach (var dir in Directory.GetDirectories(sourceDir))
                count += CopyTree(dir, Path.Combine(targetDir, Path.GetFileName(dir)), extensions);
            return count;
        }

        static int CopyFiles(string sourceDir, string targetDir, params string[] extensions)
        {
            if (!Directory.Exists(sourceDir)) return 0;
            int count = 0;
            Directory.CreateDirectory(targetDir);
            foreach (var file in Directory.GetFiles(sourceDir))
            {
                if (!Matches(file, extensions) || file.EndsWith(".meta")) continue;
                File.Copy(file, Path.Combine(targetDir, Path.GetFileName(file)), true);
                count++;
            }
            return count;
        }

        static bool Matches(string file, string[] extensions)
        {
            foreach (var e in extensions)
                if (file.EndsWith(e, System.StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
    }
}
