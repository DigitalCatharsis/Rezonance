using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace Resonance.Scenario
{
    public sealed class SaveInfo
    {
        public int Slot;            // -1 for autosave
        public bool IsAutosave;
        public long SavedAtUnix;
        public string Game;
        public string Act;
        public string Preview;
        public string FileName;

        public string SavedAtText
        {
            get
            {
                try { return DateTimeOffset.FromUnixTimeSeconds(SavedAtUnix).LocalDateTime.ToString("dd.MM.yyyy HH:mm", CultureInfo.CurrentCulture); }
                catch { return "—"; }
            }
        }
    }

    /// <summary>
    /// Slot persistence: autosave + 12 manual slots as JSON files in persistentDataPath.
    /// Works unchanged on PC/mobile/console; every write is atomic (tmp file then replace).
    /// </summary>
    public static class ScenarioSaves
    {
        public const int ManualSlots = 12;
        const int Version = 1;

        public static string Folder => Path.Combine(Application.persistentDataPath, "Rezonance", "saves");

        static string FileFor(int slot) => Path.Combine(Folder, slot < 0 ? "autosave.json" : "slot_" + slot + ".json");

        public static void Save(int slot, VnRuntime runtime, string gameName)
        {
            if (runtime == null) return;
            try
            {
                Directory.CreateDirectory(Folder);
                string preview = LastPreview(runtime);
                var sb = new StringBuilder();
                sb.Append("{\"version\":").Append(Version)
                  .Append(",\"game\":\"").Append(Esc(gameName)).Append('"')
                  .Append(",\"act\":\"").Append(Esc(runtime.ActLabel)).Append('"')
                  .Append(",\"preview\":\"").Append(Esc(preview)).Append('"')
                  .Append(",\"savedAt\":").Append(DateTimeOffset.Now.ToUnixTimeSeconds())
                  .Append(",\"state\":\"").Append(Esc(runtime.ExportState())).Append('"')
                  .Append('}');
                string target = FileFor(slot);
                string tmp = target + ".tmp";
                File.WriteAllText(tmp, sb.ToString());
                if (File.Exists(target)) File.Replace(tmp, target, null);
                else File.Move(tmp, target);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[ScenarioSaves] save failed: " + e.Message);
            }
        }

        public static bool TryLoad(int slot, VnRuntime runtime)
        {
            try
            {
                string path = FileFor(slot);
                if (!File.Exists(path)) return false;
                var root = JsonValue.Parse(File.ReadAllText(path));
                string state = root.Get("state")?.Str;
                if (string.IsNullOrEmpty(state)) return false;
                runtime.ImportState(state);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[ScenarioSaves] load failed: " + e.Message);
                return false;
            }
        }

        public static List<SaveInfo> ListAll()
        {
            var list = new List<SaveInfo>();
            for (int slot = -1; slot < ManualSlots; slot++)
            {
                var info = ReadInfo(slot);
                if (info != null) list.Add(info);
            }
            return list;
        }

        public static SaveInfo ReadInfo(int slot)
        {
            try
            {
                string path = FileFor(slot);
                if (!File.Exists(path)) return null;
                var root = JsonValue.Parse(File.ReadAllText(path));
                return new SaveInfo
                {
                    Slot = slot,
                    IsAutosave = slot < 0,
                    SavedAtUnix = (long)(root.Get("savedAt")?.Number ?? 0),
                    Game = root.GetString("game"),
                    Act = root.GetString("act"),
                    Preview = root.GetString("preview"),
                    FileName = Path.GetFileName(path)
                };
            }
            catch { return null; }
        }

        /// <summary>Slot to continue from: the most recent of autosave and manual slots.</summary>
        public static int LatestSlot()
        {
            int best = -2;
            long bestTime = -1;
            for (int slot = -1; slot < ManualSlots; slot++)
            {
                var info = ReadInfo(slot);
                if (info == null || info.SavedAtUnix <= bestTime) continue;
                bestTime = info.SavedAtUnix;
                best = slot;
            }
            return best == -2 ? -3 : best;
        }

        public static void Delete(int slot)
        {
            try
            {
                string path = FileFor(slot);
                if (File.Exists(path)) File.Delete(path);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[ScenarioSaves] delete failed: " + e.Message);
            }
        }

        static string LastPreview(VnRuntime runtime)
        {
            var h = runtime.History;
            for (int i = h.Count - 1; i >= 0; i--)
            {
                string text = h[i].Text;
                if (string.IsNullOrEmpty(text)) continue;
                if (h[i].Kind == StmtKind.Heading) continue;
                text = text.Trim();
                return text.Length > 90 ? text.Substring(0, 90) + "…" : text;
            }
            return string.Empty;
        }

        static string Esc(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            var sb = new StringBuilder(s.Length + 8);
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append(' ');
                        else sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }
    }
}
