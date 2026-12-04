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
        const string SettingsFile = "G:/Resonanse/ScenarioConverter/settings.json";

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
            if (!File.Exists(SettingsFile)) return null;
            string text = File.ReadAllText(SettingsFile);
            return ExtractJsonString(text, "LastOutputDirectory");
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
            int copied = 0;
            Directory.CreateDirectory(ResourcesTarget);

            foreach (var file in Directory.GetFiles(outputDir, "*.json"))
            {
                string name = Path.GetFileNameWithoutExtension(file);
                if (name.EndsWith("_VALIDATION")) continue;
                File.Copy(file, Path.Combine(ResourcesTarget, Path.GetFileName(file)), true);
                copied++;
            }

            copied += CopyTree(Path.Combine(ProjectScenarioRoot, "Placeholders"),
                               Path.Combine(ResourcesTarget, "Placeholders"), ".png", ".wav");
            copied += CopyFiles(Path.Combine(ProjectScenarioRoot, "Characters"),
                               Path.Combine(ResourcesTarget, "Characters"), ".png");

            AssetDatabase.Refresh();
            Debug.Log($"[ScenarioImporter] imported {copied} files from {outputDir}");
            EditorUtility.DisplayDialog("Scenario import",
                $"Сценарий и ресурсы импортированы в\n{ResourcesTarget}\nФайлов: {copied}", "OK");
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
