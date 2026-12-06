using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using Resonance.Scenario;

namespace Resonance.Expedition
{
    public sealed class ExpeditionSaveInfo
    {
        public int Slot;                 // -1 autosave
        public bool IsAutosave;
        public long SavedAtUnix;
        public string ExpeditionId;
        public string ExpeditionName;
        public string Status;            // active | completed | failed
        public string FileName;
        public string NodeLabel;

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
    /// Expedition persistence companion to ScenarioSaves (same folder, atomic writes).
    /// The novel slot and the expedition slot are linked by number: a mid-run novel save
    /// writes both files; loading restores both.
    /// </summary>
    public static class ExpeditionSaves
    {
        // v1: initial shape. v2: adds a .bak mirror and an explicit version chain on load;
        // the state blob itself stayed additive (missing fields default), so v1 loads as-is.
        const int Version = 2;
        // Oldest on-disk format this build can still read (migration chain lives in TryLoad).
        const int MinSupportedVersion = 1;

        static string Folder => ScenarioSaves.Folder;
        static string FileFor(int slot) => Path.Combine(Folder, slot < 0 ? "exp_autosave.json" : "exp_slot_" + slot + ".json");
        static string BakFor(int slot) => FileFor(slot) + ".bak";

        public static void Save(int slot, ExpeditionRuntime rt)
        {
            if (rt == null) return;
            try
            {
                Directory.CreateDirectory(Folder);
                var sb = new StringBuilder();
                sb.Append("{\"version\":").Append(Version)
                  .Append(",\"expedition\":\"").Append(Esc(rt.Cfg.Id)).Append('"')
                  .Append(",\"expedition_name\":\"").Append(Esc(rt.Cfg.NameRu)).Append('"')
                  .Append(",\"status\":\"").Append(Esc(rt.Stage.ToString())).Append('"')
                  .Append(",\"node\":\"").Append(Esc(rt.CurrentNodeId)).Append('"')
                  .Append(",\"savedAt\":").Append(DateTimeOffset.Now.ToUnixTimeSeconds())
                  .Append(",\"state\":\"").Append(Esc(rt.ExportState())).Append('"')
                  .Append('}');
                string target = FileFor(slot);
                string tmp = target + ".tmp";
                File.WriteAllText(tmp, sb.ToString());
                if (File.Exists(target))
                {
                    try { File.Copy(target, BakFor(slot), true); } catch { }
                    File.Replace(tmp, target, null);
                }
                else File.Move(tmp, target);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[ExpeditionSaves] save failed: " + e.Message);
            }
        }

        public static ExpeditionRuntime TryLoad(int slot, ExpeditionLibrary lib)
        {
            var rt = TryLoadFrom(FileFor(slot), slot, lib);
            if (rt != null) return rt;
            // §48: if the primary file is corrupt, try the previous generation.
            var bak = BakFor(slot);
            if (File.Exists(bak))
            {
                Debug.LogWarning("[ExpeditionSaves] primary unreadable, trying .bak for slot " + slot);
                rt = TryLoadFrom(bak, slot, lib);
                if (rt != null) Debug.LogWarning("[ExpeditionSaves] recovered from .bak, slot " + slot);
            }
            return rt;
        }

        static ExpeditionRuntime TryLoadFrom(string path, int slot, ExpeditionLibrary lib)
        {
            try
            {
                if (!File.Exists(path)) return null;
                var root = JsonValue.Parse(File.ReadAllText(path));
                int v = (int)(root.Get("version")?.Number ?? 1);
                if (v < MinSupportedVersion || v > Version + 8)
                {
                    Debug.LogWarning("[ExpeditionSaves] slot " + slot + " version " + v + " unsupported by build " + Version);
                    return null;
                }
                // Migration chain: future breaking formats add Migrate(root, from, slot) steps here.
                // v1 → v2 was additive (.bak mirror + stamp), nothing to rewrite.
                string state = root.Get("state")?.Str;
                if (string.IsNullOrEmpty(state)) return null;
                return ExpeditionRuntime.ImportState(lib, state);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[ExpeditionSaves] load failed: " + e.Message);
                return null;
            }
        }

        public static ExpeditionSaveInfo ReadInfo(int slot)
        {
            try
            {
                string path = FileFor(slot);
                if (!File.Exists(path)) return null;
                var root = JsonValue.Parse(File.ReadAllText(path));
                return new ExpeditionSaveInfo
                {
                    Slot = slot,
                    IsAutosave = slot < 0,
                    SavedAtUnix = (long)(root.Get("savedAt")?.Number ?? 0),
                    ExpeditionId = root.GetString("expedition"),
                    ExpeditionName = root.GetString("expedition_name"),
                    Status = root.GetString("status"),
                    NodeLabel = root.GetString("node"),
                    FileName = Path.GetFileName(path)
                };
            }
            catch { return null; }
        }

        public static List<ExpeditionSaveInfo> ListActive()
        {
            var list = new List<ExpeditionSaveInfo>();
            for (int slot = -1; slot < ScenarioSaves.ManualSlots; slot++)
            {
                var info = ReadInfo(slot);
                if (info != null && info.Status != "Completed" && info.Status != "Failed") list.Add(info);
            }
            return list;
        }

        public static void Delete(int slot)
        {
            try
            {
                string path = FileFor(slot);
                if (File.Exists(path)) File.Delete(path);
                string bak = BakFor(slot);
                if (File.Exists(bak)) File.Delete(bak);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[ExpeditionSaves] delete failed: " + e.Message);
            }
        }

        public static int LinkSlotForNovelSlot(int slot) => slot; // same numbering by design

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
