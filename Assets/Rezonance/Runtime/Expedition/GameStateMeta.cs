using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using Resonance.Scenario;

namespace Resonance.State
{
    /// <summary>
    /// One persistent character record shared by VISUAL NOVEL / EXPEDITION / COMBAT.
    /// hp &lt; 0 means "never participated" (use the definition default).
    /// </summary>
    public sealed class MetaCharacter
    {
        public string Id;
        public double Hp = -1;
        public double HpMax = -1;
        public string WoundLevel = "none";      // none | light | severe
        public bool Down;
        public string WeaponId;
        public string ArmorId;
        // v3 (combat): equipped active skills, personal consumables, residual stress (надлом)
        public List<string> Loadout;
        public Dictionary<string, int> Stocks;
        public double Stress = -1;
        public readonly List<MetaStatus> Statuses = new List<MetaStatus>();
    }

    public sealed class MetaStatus
    {
        public string Id;
        public int RemainingUnits;              // time units left in the campaign clock; 0 = until cured
    }

    /// <summary>
    /// Cross-mode game state: the single source of truth for character health/wounds/statuses
    /// and the shared stash (out-of-expedition inventory). Lives next to the save slots, is
    /// versioned, written atomically with a .bak fallback, and migrates old files in place.
    /// The novel keeps owning story flags; this layer carries the physical state (§5 of the task).
    /// </summary>
    public static class GameStateMeta
    {
        public const int CurrentVersion = 3;    // v1 = initial, v2 = storyVars + completed, v3 = combat loadouts/stocks/stress (additive)

        static readonly Dictionary<string, MetaCharacter> _characters = new Dictionary<string, MetaCharacter>();
        static readonly Dictionary<string, int> _stash = new Dictionary<string, int>();
        static readonly HashSet<string> _completed = new HashSet<string>();
        static readonly Dictionary<string, string> _storyVars = new Dictionary<string, string>();
        static bool _loaded;
        static bool _dirty;

        static string Folder => Resonance.Scenario.ScenarioSaves.Folder;
        static string FilePath { get { var f = Folder; return string.IsNullOrEmpty(f) ? null : Path.Combine(f, "meta_state.json"); } }
        static string BakPath { get { var p = FilePath; return p == null ? null : p + ".bak"; } }

        /// <summary>Reset everything (tests / fresh campaign).</summary>
        public static void ResetForTesting()
        {
            _characters.Clear(); _stash.Clear(); _completed.Clear(); _storyVars.Clear();
            _loaded = true; _dirty = false;
        }

        /// <summary>Start a fresh campaign without carrying physical/story meta into it.</summary>
        public static void ResetForNewGame()
        {
            ResetForTesting();
            try
            {
                var path = FilePath;
                if (!string.IsNullOrEmpty(path) && File.Exists(path)) File.Delete(path);
                var backup = BakPath;
                if (!string.IsNullOrEmpty(backup) && File.Exists(backup)) File.Delete(backup);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Meta] could not clear campaign state: " + e.Message);
            }
        }

        /// <summary>Force a re-read from disk (roundtrip verification in tests).</summary>
        public static void ReloadFromDiskForTesting()
        {
            _loaded = false;
            EnsureLoaded();
        }

        public static void EnsureLoaded()
        {
            if (_loaded) return;
            _loaded = true;
            var p = FilePath;
            if (p == null) return;
            if (TryRead(p)) return;
            var b = BakPath;
            if (b != null && File.Exists(b))
            {
                Debug.LogWarning("[Meta] primary file unreadable, falling back to .bak");
                TryRead(b);
            }
        }

        static bool TryRead(string path)
        {
            try
            {
                if (!File.Exists(path)) return false;
                var root = JsonValue.Parse(File.ReadAllText(path));
                int v = (int)(root.Get("version")?.Number ?? 1);
                if (v > CurrentVersion)
                {
                    Debug.LogWarning("[Meta] file version " + v + " is newer than engine " + CurrentVersion + "; ignoring, keeping defaults");
                    return false;
                }
                _characters.Clear(); _stash.Clear(); _completed.Clear(); _storyVars.Clear();
                if (v < 2) root = MigrateV1ToV2(root);

                foreach (var c in root.GetArray("characters") ?? new List<JsonValue>())
                {
                    var mc = new MetaCharacter
                    {
                        Id = c.GetString("id"),
                        Hp = ExpNum(c.Get("hp"), -1),
                        HpMax = ExpNum(c.Get("hpMax"), -1),
                        WoundLevel = c.GetString("wound", "none"),
                        Down = ExpBool(c.Get("down")),
                        WeaponId = EmptyToNull(c.GetString("weapon")),
                        ArmorId = EmptyToNull(c.GetString("armor")),
                    };
                    if (string.IsNullOrEmpty(mc.Id)) continue;
                    foreach (var s in c.GetArray("statuses") ?? new List<JsonValue>())
                        mc.Statuses.Add(new MetaStatus { Id = s.GetString("id"), RemainingUnits = (int)(s.Get("rem")?.Number ?? 0) });
                    var lo = c.GetArray("loadout");
                    if (lo != null)
                    {
                        mc.Loadout = new List<string>();
                        foreach (var x in lo) if (!string.IsNullOrEmpty(x.Str)) mc.Loadout.Add(x.Str);
                    }
                    var stk = c.Get("stocks");
                    if (stk != null && stk.Kind == JsonKind.Object)
                    {
                        mc.Stocks = new Dictionary<string, int>();
                        foreach (var kv in stk.Obj) { int n = (int)(kv.Value?.Number ?? 0); if (!string.IsNullOrEmpty(kv.Key) && n > 0) mc.Stocks[kv.Key] = n; }
                    }
                    var stv = c.Get("stress");
                    if (stv != null && stv.Kind == JsonKind.Number) mc.Stress = stv.Number;
                    _characters[mc.Id] = mc;
                }
                foreach (var it in root.GetArray("stash") ?? new List<JsonValue>())
                {
                    string id = it.GetString("id");
                    int n = (int)(it.Get("count")?.Number ?? 0);
                    if (!string.IsNullOrEmpty(id) && n > 0) _stash[id] = n;
                }
                foreach (var e in root.GetArray("completed") ?? new List<JsonValue>())
                    if (e.Kind == JsonKind.String && !string.IsNullOrEmpty(e.Str)) _completed.Add(e.Str);
                foreach (var kv in root.GetArray("storyVars") ?? new List<JsonValue>())
                {
                    string k = kv.GetString("k");
                    if (!string.IsNullOrEmpty(k)) _storyVars[k] = kv.GetString("v", "");
                }
                _dirty = false;
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Meta] read failed (" + Path.GetFileName(path) + "): " + e.Message);
                return false;
            }
        }

        /// <summary>v1 had no "storyVars"/"completed" keys; missing keys simply default (§47: additive migration).</summary>
        static JsonValue MigrateV1ToV2(JsonValue root)
        {
            // v1 → v2 was purely additive: the parser defaults handle absent fields,
            // we only stamp the version. Kept as an explicit step so future breaking
            // migrations have a chain point and renamed IDs have a place to live.
            return root;
        }

        /// <summary>Remove persisted files (tests).</summary>
        public static void DeleteFilesForTesting()
        {
            try
            {
                var p = FilePath;
                if (p != null && File.Exists(p)) File.Delete(p);
                var b = BakPath;
                if (b != null && File.Exists(b)) File.Delete(b);
            }
            catch { }
        }

        // ---------------- read/write API ----------------

        public static MetaCharacter Character(string id)
        {
            EnsureLoaded();
            MetaCharacter mc;
            if (!_characters.TryGetValue(id, out mc))
            {
                mc = new MetaCharacter { Id = id };
                _characters[id] = mc;
            }
            return mc;
        }

        public static bool HasCharacter(string id)
        {
            EnsureLoaded();
            return _characters.ContainsKey(id) && _characters[id].Hp >= 0;
        }

        public static void SetCharacter(MetaCharacter mc)
        {
            if (mc == null || string.IsNullOrEmpty(mc.Id)) return;
            EnsureLoaded();
            _characters[mc.Id] = mc;
            _dirty = true;
        }

        public static IReadOnlyDictionary<string, int> Stash
        {
            get { EnsureLoaded(); return _stash; }
        }

        public static void AddToStash(string itemId, int count)
        {
            EnsureLoaded();
            if (string.IsNullOrEmpty(itemId) || count <= 0) return;
            _stash.TryGetValue(itemId, out int cur);
            _stash[itemId] = cur + count;
            _dirty = true;
        }

        public static bool TakeFromStash(string itemId, int count)
        {
            EnsureLoaded();
            if (string.IsNullOrEmpty(itemId) || count <= 0) return false;
            _stash.TryGetValue(itemId, out int cur);
            if (cur < count) return false;
            if (cur == count) _stash.Remove(itemId); else _stash[itemId] = cur - count;
            _dirty = true;
            return true;
        }

        public static void ClearStash()
        {
            EnsureLoaded();
            _stash.Clear();
            _dirty = true;
        }

        public static bool IsCompleted(string expeditionId)
        {
            EnsureLoaded();
            return _completed.Contains(expeditionId);
        }

        public static void MarkCompleted(string expeditionId)
        {
            if (string.IsNullOrEmpty(expeditionId)) return;
            EnsureLoaded();
            _completed.Add(expeditionId);
            _dirty = true;
        }

        public static string StoryVar(string key, string def = null)
        {
            EnsureLoaded();
            string v;
            return _storyVars.TryGetValue(key, out v) ? v : def;
        }

        public static void SetStoryVar(string key, string value)
        {
            if (string.IsNullOrEmpty(key)) return;
            EnsureLoaded();
            _storyVars[key] = value ?? "";
            _dirty = true;
        }

        // ---------------- v3: combat carry-over (loadout / personal stocks / stress) ----------------

        /// <summary>Persisted 5-skill loadout; null = never saved yet (use the character default).</summary>
        public static List<string> GetLoadout(string characterId)
        {
            var c = Character(characterId);
            return c.Loadout != null && c.Loadout.Count > 0 ? new List<string>(c.Loadout) : null;
        }

        public static void SetLoadout(string characterId, List<string> skillIds)
        {
            if (string.IsNullOrEmpty(characterId)) return;
            var c = Character(characterId);
            c.Loadout = skillIds != null ? new List<string>(skillIds) : null;
            _dirty = true;
        }

        /// <summary>Personal consumable stock; null = never saved (use character defaults).</summary>
        public static Dictionary<string, int> GetStocks(string characterId)
        {
            var c = Character(characterId);
            if (c.Stocks == null) return null;
            var copy = new Dictionary<string, int>();
            foreach (var kv in c.Stocks) if (kv.Value > 0) copy[kv.Key] = kv.Value;
            return copy;
        }

        public static void SetStocks(string characterId, Dictionary<string, int> stocks)
        {
            if (string.IsNullOrEmpty(characterId)) return;
            var c = Character(characterId);
            c.Stocks = stocks != null ? new Dictionary<string, int>(stocks) : null;
            _dirty = true;
        }

        /// <summary>Residual stress carried out of battle; -1 = none recorded.</summary>
        public static double GetStress(string characterId) { return Character(characterId).Stress; }

        public static void SetStress(string characterId, double stress)
        {
            if (string.IsNullOrEmpty(characterId)) return;
            Character(characterId).Stress = stress;
            _dirty = true;
        }

        public static void Save()
        {
            var p = FilePath;
            if (p == null || !_dirty) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(p));
                var sb = new StringBuilder(2048);
                sb.Append("{\"version\":").Append(CurrentVersion);
                sb.Append(",\"savedAt\":").Append(DateTimeOffset.Now.ToUnixTimeSeconds());
                sb.Append(",\"characters\":[");
                bool first = true;
                foreach (var kv in _characters)
                {
                    var c = kv.Value;
                    if (c.Hp < 0 && c.WoundLevel == "none" && c.Statuses.Count == 0 && c.WeaponId == null && c.ArmorId == null && !c.Down
                        && c.Loadout == null && c.Stocks == null && c.Stress < 0) continue;
                    if (!first) sb.Append(','); first = false;
                    sb.Append("{\"id\":\"").Append(Esc(c.Id)).Append('"');
                    sb.Append(",\"hp\":").Append(c.Hp.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    sb.Append(",\"hpMax\":").Append(c.HpMax.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    sb.Append(",\"wound\":\"").Append(Esc(c.WoundLevel)).Append('"');
                    sb.Append(",\"down\":").Append(c.Down ? "true" : "false");
                    sb.Append(",\"weapon\":\"").Append(Esc(c.WeaponId ?? "")).Append('"');
                    sb.Append(",\"armor\":\"").Append(Esc(c.ArmorId ?? "")).Append('"');
                    sb.Append(",\"statuses\":[");
                    for (int i = 0; i < c.Statuses.Count; i++)
                    {
                        if (i > 0) sb.Append(',');
                        sb.Append("{\"id\":\"").Append(Esc(c.Statuses[i].Id)).Append("\",\"rem\":").Append(c.Statuses[i].RemainingUnits).Append('}');
                    }
                    sb.Append("]");
                    if (c.Loadout != null && c.Loadout.Count > 0)
                    {
                        sb.Append(",\"loadout\":[");
                        for (int i = 0; i < c.Loadout.Count; i++) { if (i > 0) sb.Append(','); sb.Append('"').Append(Esc(c.Loadout[i])).Append('"'); }
                        sb.Append(']');
                    }
                    if (c.Stocks != null && c.Stocks.Count > 0)
                    {
                        sb.Append(",\"stocks\":{");
                        bool fs = true;
                        foreach (var stk in c.Stocks)
                        {
                            if (stk.Value <= 0) continue;
                            if (!fs) sb.Append(','); fs = false;
                            sb.Append('"').Append(Esc(stk.Key)).Append("\":").Append(stk.Value);
                        }
                        sb.Append('}');
                    }
                    if (c.Stress >= 0)
                        sb.Append(",\"stress\":").Append(c.Stress.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    sb.Append('}');
                }
                sb.Append("],\"stash\":[");
                first = true;
                foreach (var kv in _stash)
                {
                    if (kv.Value <= 0) continue;
                    if (!first) sb.Append(','); first = false;
                    sb.Append("{\"id\":\"").Append(Esc(kv.Key)).Append("\",\"count\":").Append(kv.Value).Append('}');
                }
                sb.Append("],\"completed\":[");
                first = true;
                foreach (var e in _completed) { if (!first) sb.Append(','); first = false; sb.Append('"').Append(Esc(e)).Append('"'); }
                sb.Append("],\"storyVars\":[");
                first = true;
                foreach (var kv in _storyVars) { if (!first) sb.Append(','); first = false; sb.Append("{\"k\":\"").Append(Esc(kv.Key)).Append("\",\"v\":\"").Append(Esc(kv.Value)).Append("\"}"); }
                sb.Append("]}");

                File.WriteAllText(p + ".tmp", sb.ToString());
                if (File.Exists(p))
                {
                    File.Copy(p, BakPath, true);
                    File.Replace(p + ".tmp", p, null);
                }
                else File.Move(p + ".tmp", p);
                _dirty = false;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Meta] save failed: " + e.Message);
            }
        }

        // ---------------- helpers ----------------

        static double ExpNum(JsonValue v, double def) { return v == null ? def : v.Number; }
        static bool ExpBool(JsonValue v) { return v != null && v.Kind == JsonKind.Bool ? v.Bool : v != null && v.Kind == JsonKind.Number && v.Number != 0; }
        static string EmptyToNull(string s) { return string.IsNullOrEmpty(s) ? null : s; }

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
