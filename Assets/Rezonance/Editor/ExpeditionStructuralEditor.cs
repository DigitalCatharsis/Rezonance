using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Resonance.Verify
{
    // ============================================================
    //  Structural content editors (Этап 6).
    //  Deliberately NOT textareas over raw JSON: every value is edited with a typed widget
    //  (text, number, toggle, list rows with add/remove/move, nested foldouts), entries can be
    //  created from a sibling template and removed, ids and cross-file references are validated,
    //  and expeditions get a route-graph tab (links, one_way_from, conditions).
    // ============================================================

    // ---------------- mutable ordered JSON DOM ----------------

    internal enum JKind { Null, Bool, Num, Str, Arr, Obj }

    internal sealed class JNode
    {
        public JKind Kind;
        public bool B;
        public double N;
        public bool IsInt;
        public string S;
        public List<JNode> Arr = new List<JNode>();
        public List<KeyValuePair<string, JNode>> Obj = new List<KeyValuePair<string, JNode>>();

        public static JNode Str(string s) => new JNode { Kind = JKind.Str, S = s ?? "" };
        public static JNode Num(double v, bool isInt = false) => new JNode { Kind = JKind.Num, N = v, IsInt = isInt };
        public static JNode Bool(bool v) => new JNode { Kind = JKind.Bool, B = v };
        public static JNode ArrOf() => new JNode { Kind = JKind.Arr };
        public static JNode ObjOf() => new JNode { Kind = JKind.Obj };

        public JNode Get(string key)
        {
            if (Kind != JKind.Obj) return null;
            foreach (var kv in Obj) if (kv.Key == key) return kv.Value;
            return null;
        }
        public void Set(string key, JNode v)
        {
            for (int i = 0; i < Obj.Count; i++) if (Obj[i].Key == key) { Obj[i] = new KeyValuePair<string, JNode>(key, v); return; }
            Obj.Add(new KeyValuePair<string, JNode>(key, v));
        }
        public string Id => Kind == JKind.Obj ? (Get("id")?.S ?? "") : "";
    }

    internal static class JDoc
    {
        public static JNode Parse(string text)
        {
            int p = 0;
            var v = ParseValue(text, ref p);
            return v ?? JNode.ObjOf();
        }

        static void Skip(string s, ref int p)
        {
            while (p < s.Length && (char.IsWhiteSpace(s[p]))) p++;
            if (p + 1 < s.Length && s[p] == '/' && s[p + 1] == '/')
                while (p < s.Length && s[p] != '\n') p++;
        }

        static JNode ParseValue(string s, ref int p)
        {
            Skip(s, ref p);
            if (p >= s.Length) return null;
            char c = s[p];
            if (c == '{') return ParseObj(s, ref p);
            if (c == '[') return ParseArr(s, ref p);
            if (c == '"') return JNode.Str(ParseStr(s, ref p));
            if (c == 't') { p += 4; return JNode.Bool(true); }
            if (c == 'f') { p += 5; return JNode.Bool(false); }
            if (c == 'n') { p += 4; return new JNode { Kind = JKind.Null }; }
            int start = p;
            while (p < s.Length && "+-.eE0123456789".IndexOf(s[p]) >= 0) p++;
            string raw = s.Substring(start, p - start);
            double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double d);
            return JNode.Num(d, !raw.Contains(".") && !raw.Contains("e") && !raw.Contains("E"));
        }

        static JNode ParseObj(string s, ref int p)
        {
            var o = JNode.ObjOf(); p++;
            Skip(s, ref p);
            if (p < s.Length && s[p] == '}') { p++; return o; }
            while (p < s.Length)
            {
                Skip(s, ref p);
                string key = ParseStr(s, ref p);
                Skip(s, ref p);
                if (p < s.Length && s[p] == ':') p++;
                var v = ParseValue(s, ref p);
                o.Set(key, v ?? new JNode { Kind = JKind.Null });
                Skip(s, ref p);
                if (p < s.Length && s[p] == ',') { p++; continue; }
                if (p < s.Length && s[p] == '}') { p++; break; }
                break;
            }
            return o;
        }

        static JNode ParseArr(string s, ref int p)
        {
            var a = JNode.ArrOf(); p++;
            Skip(s, ref p);
            if (p < s.Length && s[p] == ']') { p++; return a; }
            while (p < s.Length)
            {
                var v = ParseValue(s, ref p);
                if (v != null) a.Arr.Add(v);
                Skip(s, ref p);
                if (p < s.Length && s[p] == ',') { p++; continue; }
                if (p < s.Length && s[p] == ']') { p++; break; }
                break;
            }
            return a;
        }

        static string ParseStr(string s, ref int p)
        {
            var sb = new StringBuilder();
            if (p < s.Length && s[p] == '"') p++;
            while (p < s.Length)
            {
                char c = s[p++];
                if (c == '"') break;
                if (c == '\\' && p < s.Length)
                {
                    char e = s[p++];
                    switch (e)
                    {
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'u':
                            if (p + 4 <= s.Length)
                            {
                                int cp = int.Parse(s.Substring(p, 4), NumberStyles.HexNumber);
                                p += 4; sb.Append((char)cp);
                            }
                            break;
                        default: sb.Append(e); break;
                    }
                }
                else sb.Append(c);
            }
            return sb.ToString();
        }

        public static string Write(JNode n)
        {
            var sb = new StringBuilder();
            WriteNode(sb, n, 0);
            sb.Append('\n');
            return sb.ToString();
        }

        static void WriteNode(StringBuilder sb, JNode n, int depth)
        {
            switch (n.Kind)
            {
                case JKind.Null: sb.Append("null"); break;
                case JKind.Bool: sb.Append(n.B ? "true" : "false"); break;
                case JKind.Num: sb.Append(n.IsInt ? ((long)n.N).ToString(CultureInfo.InvariantCulture) : n.N.ToString("0.####", CultureInfo.InvariantCulture)); break;
                case JKind.Str: WriteStr(sb, n.S); break;
                case JKind.Arr:
                    if (n.Arr.Count == 0) { sb.Append("[]"); break; }
                    bool compact = n.Arr.All(e => e.Kind == JKind.Str || e.Kind == JKind.Num || e.Kind == JKind.Bool);
                    if (compact)
                    {
                        sb.Append('[');
                        for (int i = 0; i < n.Arr.Count; i++) { if (i > 0) sb.Append(", "); WriteNode(sb, n.Arr[i], depth); }
                        sb.Append(']');
                        break;
                    }
                    sb.Append("[\n");
                    for (int i = 0; i < n.Arr.Count; i++)
                    {
                        Indent(sb, depth + 1);
                        WriteNode(sb, n.Arr[i], depth + 1);
                        sb.Append(i < n.Arr.Count - 1 ? ",\n" : "\n");
                    }
                    Indent(sb, depth); sb.Append(']');
                    break;
                case JKind.Obj:
                    if (n.Obj.Count == 0) { sb.Append("{}"); break; }
                    bool inlineAll = n.Obj.All(kv => kv.Value.Kind != JKind.Obj && kv.Value.Kind != JKind.Arr
                                                    || (kv.Value.Kind == JKind.Arr && kv.Value.Arr.Count == 0)
                                                    || (kv.Value.Kind == JKind.Obj && kv.Value.Obj.Count == 0))
                                     && n.Obj.Sum(kv => (kv.Value.Kind == JKind.Str ? (kv.Value.S?.Length ?? 0) : 3) + kv.Key.Length) < 110;
                    if (inlineAll)
                    {
                        sb.Append("{ ");
                        for (int i = 0; i < n.Obj.Count; i++)
                        {
                            var kv = n.Obj[i];
                            sb.Append('"').Append(kv.Key).Append("\": ");
                            WriteNode(sb, kv.Value, depth);
                            if (i < n.Obj.Count - 1) sb.Append(", ");
                        }
                        sb.Append(" }");
                        break;
                    }
                    sb.Append("{\n");
                    for (int i = 0; i < n.Obj.Count; i++)
                    {
                        var kv = n.Obj[i];
                        Indent(sb, depth + 1);
                        sb.Append('"').Append(kv.Key).Append("\": ");
                        WriteNode(sb, kv.Value, depth + 1);
                        sb.Append(i < n.Obj.Count - 1 ? ",\n" : "\n");
                    }
                    Indent(sb, depth); sb.Append('}');
                    break;
            }
        }

        static void Indent(StringBuilder sb, int d) { for (int i = 0; i < d; i++) sb.Append("  "); }

        static void WriteStr(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char c in s ?? "")
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append('\r'); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append(' ');
                        else sb.Append(c);   // cyrillic stays readable, the files are hand-editable
                        break;
                }
            }
            sb.Append('"');
        }
    }

    // ---------------- editor window ----------------

    public class ExpeditionStructuralEditor : EditorWindow
    {
        static readonly string[] Files =
        {
            "00_core.json", "10_items.json", "20_objects.json", "30_rooms.json", "40_events.json",
            "50_enemies_encounters.json", "60_combats.json", "62_battles.json", "70_quests.json", "80_expeditions.json",
        };

        static readonly HashSet<string> ListSections = new HashSet<string> { "version", "_comment", "system_map" };

        string _folder => Path.Combine(Application.dataPath, "Rezonance/Resources/Rezonance/expedition");

        Dictionary<string, JNode> _docs = new Dictionary<string, JNode>();
        string _file; string _section; JNode _selected;
        Vector2 _scrollL, _scrollR;
        bool _dirty;
        List<string> _validation = new List<string>();
        readonly HashSet<string> _fold = new HashSet<string>();
        string _search = "";

        [MenuItem("Rezonance/Expedition Editors/Структурный редактор (все файлы)")]
        public static void Open()
        {
            var w = GetWindow<ExpeditionStructuralEditor>("Контент (структурно)");
            w.minSize = new Vector2(860, 560);
            w.LoadAll();
        }

        void LoadAll()
        {
            _docs.Clear();
            foreach (var f in Files)
            {
                string path = Path.Combine(_folder, f);
                if (!File.Exists(path)) continue;
                try { _docs[f] = JDoc.Parse(File.ReadAllText(path)); }
                catch (Exception e) { _docs[f] = JNode.ObjOf(); Debug.LogError("[StructuralEditor] parse " + f + ": " + e.Message); }
            }
            if (_file == null || !_docs.ContainsKey(_file)) _file = _docs.Keys.FirstOrDefault();
            _selected = null; _section = null;
            foreach (var id in new[] { "id", "kind", "width", "height", "ap", "move_ap", "round_limit", "win", "terrain", "x", "y", "enemies", "party", "cells", "battle_scenarios", "enemies", "items", "rooms", "events", "objects", "statuses", "abilities", "ai_archetypes", "combat_defaults", "combats", "quests", "expeditions", "regions", "characters", "encounters" })
                _fold.Add("§" + id);
            _fold.Add("§version"); _fold.Add("§_comment"); _fold.Add("§system_map");
        }

        void SaveFile(string f)
        {
            if (!_docs.TryGetValue(f, out var doc)) return;
            string path = Path.Combine(_folder, f);
            File.WriteAllText(path, JDoc.Write(doc));
            _dirty = false;
            AssetDatabase.Refresh();
            Debug.Log("[StructuralEditor] saved " + f);
        }

        void OnGUI()
        {
            if (_docs.Count == 0) LoadAll();

            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                if (GUILayout.Button("Загрузить с диска", EditorStyles.toolbarButton, GUILayout.Width(130))) LoadAll();
                if (GUILayout.Button("Сохранить файл", EditorStyles.toolbarButton, GUILayout.Width(110)) && _file != null) SaveFile(_file);
                if (GUILayout.Button("Проверить ссылки", EditorStyles.toolbarButton, GUILayout.Width(120))) Validate();
                GUILayout.Label(_dirty ? "● изменено" : "", GUILayout.Width(70));
                GUILayout.FlexibleSpace();
            }

            GUILayout.BeginHorizontal();
            DrawTree();
            GUILayout.EndHorizontal();

            if (_validation.Count > 0)
            {
                GUILayout.BeginVertical("box");
                GUILayout.Label("Валидация:", EditorStyles.boldLabel);
                _scrollR = GUILayout.BeginScrollView(_scrollR, GUILayout.MaxHeight(140));
                foreach (var v in _validation.Take(80)) GUILayout.Label(v);
                GUILayout.EndScrollView();
                GUILayout.EndVertical();
            }
        }

        void DrawTree()
        {
            // left: file / section / entry
            GUILayout.BeginVertical(GUILayout.Width(280));
            _scrollL = GUILayout.BeginScrollView(_scrollL);
            foreach (var f in Files)
            {
                if (!_docs.TryGetValue(f, out var doc)) continue;
                EditorGUILayout.Foldout(_fold.Contains("F" + f) || f == _file, f, true);
                if (!(_fold.Contains("F" + f) || f == _file)) continue;
                foreach (var kv in doc.Obj)
                {
                    if (kv.Value.Kind != JKind.Arr) continue;
                    if (GUILayout.Button("  " + kv.Key + " (" + kv.Value.Arr.Count + ")", _fold.Contains("S" + f + kv.Key) || (_file == f && _section == kv.Key) ? EditorStyles.boldLabel : EditorStyles.label))
                    {
                        _file = f; _section = kv.Key; _selected = null; _fold.Add("F" + f); _fold.Add("S" + f + kv.Key);
                        GUI.FocusControl(null);
                    }
                }
            }
            GUILayout.EndScrollView();

            if (_file != null && _section != null && _docs.TryGetValue(_file, out var d) && d.Get(_section)?.Kind == JKind.Arr)
            {
                _search = GUILayout.TextField(_search, GUILayout.MaxWidth(270));
                var arr = d.Get(_section).Arr;
                foreach (var e in arr)
                {
                    string id = e.Id;
                    if (string.IsNullOrEmpty(id)) id = "<entry " + arr.IndexOf(e) + ">";
                    if (!string.IsNullOrEmpty(_search) && !id.ToLowerInvariant().Contains(_search.ToLowerInvariant())) continue;
                    if (GUILayout.Button("    " + id, _selected == e ? EditorStyles.boldLabel : EditorStyles.label)) { _selected = e; GUI.FocusControl(null); }
                }
                if (GUILayout.Button("    ＋ создать запись")) NewEntry();
            }
            GUILayout.EndVertical();

            GUILayout.Label("│");

            // right: structural form
            GUILayout.BeginVertical();
            var scroll = GUILayout.BeginScrollView(ScrollRight());
            if (_file == null) GUILayout.Label("Выберите файл слева.");
            else if (_selected != null) DrawNode(_selected, _file + "/" + _section + "/" + _selected.Id, 0);
            else if (_section != null && _docs.TryGetValue(_file, out var dd) && dd.Get(_section) != null)
                DrawNode(dd.Get(_section), _file + "/" + _section, 0);
            else GUILayout.Label("Выберите раздел или запись.");
            GUILayout.EndScrollView();
            GUILayout.EndVertical();
        }

        Vector2 _scrollR2;
        Vector2 ScrollRight() => _scrollR2;

        void NewEntry()
        {
            if (!_docs.TryGetValue(_file, out var d) || d.Get(_section)?.Kind != JKind.Arr) return;
            var arr = d.Get(_section).Arr;
            JNode proto = arr.Count > 0 ? Clone(arr[arr.Count - 1]) : JNode.ObjOf();
            if (proto.Kind == JKind.Obj)
            {
                proto.Set("id", JNode.Str("NEW_" + DateTime.Now.ToString("HHmmss")));
                // blank out localized texts of the template
                foreach (var kv in proto.Obj)
                    if (kv.Value.Kind == JKind.Str && (kv.Key.EndsWith("_ru") || kv.Key.EndsWith("_en"))) kv.Value.S = "";
            }
            arr.Add(proto);
            _selected = proto; _dirty = true;
            EditorGUIUtility.PingObject(this);
        }

        static JNode Clone(JNode n)
        {
            var c = new JNode { Kind = n.Kind, B = n.B, N = n.N, IsInt = n.IsInt, S = n.S };
            foreach (var e in n.Arr) c.Arr.Add(Clone(e));
            foreach (var kv in n.Obj) c.Obj.Add(new KeyValuePair<string, JNode>(kv.Key, Clone(kv.Value)));
            return c;
        }

        // ---------------- recursive typed form ----------------

        static readonly string[] LocKeys = { "name_ru", "name_en", "text_ru", "text_en", "desc_ru", "desc_en", "brief_ru", "brief_en", "title_ru", "title_en" };

        void DrawNode(JNode n, string path, int depth)
        {
            switch (n.Kind)
            {
                case JKind.Obj:
                    foreach (var kv in n.Obj.ToList())
                    {
                        var k = kv.Key; var v = kv.Value;
                        if (v.Kind == JKind.Str || v.Kind == JKind.Num || v.Kind == JKind.Bool || v.Kind == JKind.Null)
                            DrawLeaf(k, v);
                        else if (v.Kind == JKind.Arr)
                        {
                            if (BeginFold(path + "/" + k, k + "  [" + v.Arr.Count + "]"))
                                DrawArr(v, path + "/" + k, depth + 1);
                            EndFold();
                        }
                        else
                        {
                            if (BeginFold(path + "/" + k, k))
                                DrawNode(v, path + "/" + k, depth + 1);
                            EndFold();
                        }
                    }
                    if (GUILayout.Button("＋ поле", GUILayout.Width(90)))
                    {
                        string key = "field_" + n.Obj.Count;
                        n.Set(key, JNode.Str(""));
                        _dirty = true;
                    }
                    break;
                default:
                    DrawLeaf(null, n);
                    break;
            }
        }

        bool _foldOpen;
        bool BeginFold(string id, string label)
        {
            bool open = _fold.Contains(id);
            bool now = EditorGUILayout.BeginFoldoutHeaderGroup(open, label);
            if (now != open) { if (now) _fold.Add(id); else _fold.Remove(id); }
            _foldOpen = now;
            if (now) EditorGUILayout.BeginVertical("box");
            return now;
        }
        void EndFold()
        {
            if (_foldOpen) EditorGUILayout.EndVertical();
            EditorGUILayout.EndFoldoutHeaderGroup();
        }

        void DrawArr(JNode a, string path, int depth)
        {
            for (int i = 0; i < a.Arr.Count; i++)
            {
                var e = a.Arr[i];
                GUILayout.BeginHorizontal();
                if (e.Kind == JKind.Str || e.Kind == JKind.Num || e.Kind == JKind.Bool)
                {
                    GUILayout.Label("[" + i + "]", GUILayout.Width(32));
                    DrawLeaf(null, e);
                }
                else
                {
                    string lbl = e.Id;
                    if (BeginFold(path + "/" + i, string.IsNullOrEmpty(lbl) ? "запись " + i : lbl))
                        DrawNode(e, path + "/" + i, depth + 1);
                    EndFold();
                }
                if (GUILayout.Button("↑", GUILayout.Width(22)) && i > 0) { (a.Arr[i - 1], a.Arr[i]) = (a.Arr[i], a.Arr[i - 1]); _dirty = true; }
                if (GUILayout.Button("↓", GUILayout.Width(22)) && i < a.Arr.Count - 1) { (a.Arr[i + 1], a.Arr[i]) = (a.Arr[i], a.Arr[i + 1]); _dirty = true; }
                if (GUILayout.Button("✕", GUILayout.Width(22))) { a.Arr.RemoveAt(i); _dirty = true; GUILayout.EndHorizontal(); break; }
                GUILayout.EndHorizontal();
            }
            if (GUILayout.Button("＋ элемент", GUILayout.Width(110)))
            {
                a.Arr.Add(a.Arr.Count > 0 ? Clone(a.Arr[a.Arr.Count - 1]) : JNode.Str(""));
                _dirty = true;
            }
        }

        void DrawLeaf(string key, JNode v)
        {
            string label = string.IsNullOrEmpty(key) ? "" : Label(key);
            EditorGUI.BeginChangeCheck();
            switch (v.Kind)
            {
                case JKind.Bool:
                    v.B = EditorGUILayout.ToggleLeft(label, v.B);
                    break;
                case JKind.Num:
                    if (v.IsInt) v.N = EditorGUILayout.DelayedDoubleField(label, v.N);
                    else v.N = EditorGUILayout.DelayedDoubleField(label, v.N);
                    break;
                case JKind.Null:
                    GUILayout.Label(label + " (null)");
                    break;
                default:
                    if (v.S != null && (v.S.Length > 64 || v.S.Contains("\n") || key == "text_ru" || key == "text_en" || key == "desc_ru" || key == "desc_en"))
                        v.S = EditorGUILayout.TextArea(label, v.S, GUILayout.MinHeight(40));
                    else
                        v.S = EditorGUILayout.DelayedTextField(label, v.S ?? "");
                    break;
            }
            if (EditorGUI.EndChangeCheck()) _dirty = true;
        }

        static string Label(string key)
        {
            switch (key)
            {
                case "id": return "id";
                case "one_way_from": return "one_way_from (обратный проход НЕ создаётся)";
                case "links_from": return "links_from";
                case "win": return "win (rout|survive|hold|clear)";
                case "objective_zone": return "objective_zone";
                case "battle_scenario": return "battle_scenario (id из battle_scenarios)";
                case "environment": return "environment (open|corridor|tight)";
                case "terrain": return "terrain (open|half|full|block|hazard|exit|zone)";
                case "kind": return "kind";
                case "archetype": return "archetype (brute|skirmisher|sniper|support|leader|coward)";
                default: return key;
            }
        }

        // ---------------- reference validation ----------------

        void Validate()
        {
            _validation.Clear();
            var ids = new Dictionary<string, HashSet<string>>();
            string[] idSections = { "items", "enemies", "events", "encounters", "combats", "quests", "regions", "statuses", "characters", "rooms", "objects", "expeditions", "abilities", "ai_archetypes", "battle_scenarios", "rhythms", "loot_tables" };
            foreach (var f in Files)
            {
                if (!_docs.TryGetValue(f, out var d)) continue;
                foreach (var sec in idSections)
                {
                    var a = d.Get(sec);
                    if (a == null || a.Kind != JKind.Arr) continue;
                    if (!ids.TryGetValue(sec, out var set)) ids[sec] = set = new HashSet<string>();
                    foreach (var e in a.Arr)
                    {
                        string id = e.Id;
                        if (string.IsNullOrEmpty(id)) { _validation.Add(f + "/" + sec + ": запись без id"); continue; }
                        if (!set.Add(id)) _validation.Add("дубликат id " + id + " (" + sec + ", " + f + ")");
                    }
                }
            }
            // reference-bearing keys; "id" inside spawns means the ref itself
            var refKeys = new Dictionary<string, string>
            {
                { "enemy", "enemies" }, { "item", "items" }, { "status", "statuses" },
                { "scenario", "battle_scenarios" }, { "battle_scenario", "battle_scenarios" },
                { "archetype", "ai_archetypes" }, { "combat", "combats" }, { "room", "rooms" },
                { "event", "events" }, { "encounter", "encounters" }, { "quest", "quests" },
                { "weapon", "items" }, { "armor", "items" },
            };
            foreach (var f in Files)
            {
                if (!_docs.TryGetValue(f, out var d)) continue;
                WalkRefs(d, f, "", refKeys, ids);
            }
            // battle spawn references: party id -> characters, enemies id -> enemies
            foreach (var f in Files)
            {
                if (!_docs.TryGetValue(f, out var d)) continue;
                var bs = d.Get("battle_scenarios");
                if (bs == null) continue;
                foreach (var sc in bs.Arr)
                {
                    foreach (var p in sc.Get("party")?.Arr ?? new List<JNode>())
                    { var rid = p.Get("id")?.S; if (!string.IsNullOrEmpty(rid) && ids.TryGetValue("characters", out var cs) && !cs.Contains(rid)) _validation.Add(f + " " + sc.Id + ": party id '" + rid + "' не в characters"); }
                    foreach (var p in sc.Get("enemies")?.Arr ?? new List<JNode>())
                    { var rid = p.Get("id")?.S; if (!string.IsNullOrEmpty(rid) && ids.TryGetValue("enemies", out var es) && !es.Contains(rid)) _validation.Add(f + " " + sc.Id + ": enemy id '" + rid + "' не в enemies"); }
                    foreach (var p in sc.Get("reinforcements")?.Arr ?? new List<JNode>())
                    { var rid = p.Get("id")?.S; if (!string.IsNullOrEmpty(rid) && rid.StartsWith("ENEMY") && ids.TryGetValue("enemies", out var es) && !es.Contains(rid)) _validation.Add(f + " " + sc.Id + ": reinforcement '" + rid + "' не в enemies"); }
                }
            }
            if (_validation.Count == 0) _validation.Add("ok: " + ids.Sum(kv => kv.Value.Count) + " id определено, битых ссылок нет");
        }

        void WalkRefs(JNode n, string f, string path, Dictionary<string, string> refKeys, Dictionary<string, HashSet<string>> ids)
        {
            if (n == null) return;
            if (n.Kind == JKind.Obj)
                foreach (var kv in n.Obj)
                {
                    if (kv.Value.Kind == JKind.Str && refKeys.TryGetValue(kv.Key, out var sec) && ids.TryGetValue(sec, out var set))
                    {
                        string v = kv.Value.S ?? "";
                        if (!string.IsNullOrEmpty(v) && !set.Contains(v)) _validation.Add(f + " " + path + "/" + kv.Key + ": '" + v + "' не найден в " + sec);
                    }
                    WalkRefs(kv.Value, f, path + "/" + kv.Key, refKeys, ids);
                }
            else if (n.Kind == JKind.Arr)
            {
                bool abilities = path.EndsWith("party_abilities") || path.EndsWith("abilities");
                foreach (var e in n.Arr)
                {
                    if (abilities && e.Kind == JKind.Str && ids.TryGetValue("abilities", out var ab) && !string.IsNullOrEmpty(e.S) && !ab.Contains(e.S))
                        _validation.Add(f + " " + path + ": ability '" + e.S + "' не найден");
                    WalkRefs(e, f, path + "[]", refKeys, ids);
                }
            }
        }
    }

    // ---------------- route graph tab (fixed nodes, links, one-way) ----------------

    public class RouteGraphEditor : EditorWindow
    {
        JNode _doc; string _expId; Vector2 _scroll;

        [MenuItem("Rezonance/Expedition Editors/Граф маршрута (экспедиции)")]
        public static void Open() { GetWindow<RouteGraphEditor>("Граф маршрута").Load(); }

        void Load()
        {
            string path = Path.Combine(Application.dataPath, "Rezonance/Resources/Rezonance/expedition/80_expeditions.json");
            if (File.Exists(path)) _doc = JDoc.Parse(File.ReadAllText(path));
            _expId = _doc?.Get("expeditions")?.Arr.FirstOrDefault()?.Id;
        }

        void OnGUI()
        {
            if (_doc == null) { Load(); if (_doc == null) { GUILayout.Label("80_expeditions.json не найден"); return; } }
            var exps = _doc.Get("expeditions");
            GUILayout.BeginHorizontal();
            foreach (var e in exps.Arr)
                if (GUILayout.Button(e.Id, e.Id == _expId ? EditorStyles.boldLabel : EditorStyles.label, GUILayout.Width(220)))
                    _expId = e.Id;
            GUILayout.EndHorizontal();
            var exp = exps.Arr.FirstOrDefault(x => x.Id == _expId);
            var nodes = exp?.Get("fixed_nodes");
            if (nodes == null) { GUILayout.Label("У выбранной экспедиции нет fixed_nodes (генерируемый маршрут)."); return; }

            _scroll = GUILayout.BeginScrollView(_scroll);
            foreach (var n in nodes.Arr)
            {
                GUILayout.BeginVertical("box");
                GUILayout.Label(n.Id + "   тип: " + (n.Get("type")?.S ?? "?") + "   комната: " + (n.Get("room")?.S ?? "-"), EditorStyles.boldLabel);
                DrawStrList(n, "links_from", "двусторонние связи");
                DrawStrList(n, "one_way_from", "обратный проход НЕ создаётся (one_way_from)");
                var cond = n.Get("condition");
                if (cond != null && cond.Kind == JKind.Obj) GUILayout.Label("условие: " + JDoc.Write(cond).Trim());
                GUILayout.EndVertical();
            }
            GUILayout.EndScrollView();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Сохранить 80_expeditions.json"))
            {
                File.WriteAllText(Path.Combine(Application.dataPath, "Rezonance/Resources/Rezonance/expedition/80_expeditions.json"), JDoc.Write(_doc));
                AssetDatabase.Refresh();
                Debug.Log("[RouteGraph] saved");
            }
            if (GUILayout.Button("Перечитать")) Load();
            GUILayout.EndHorizontal();
        }

        void DrawStrList(JNode n, string key, string label)
        {
            GUILayout.Label(label);
            var a = n.Get(key);
            if (a == null || a.Kind != JKind.Arr) return;
            for (int i = 0; i < a.Arr.Count; i++)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(" → ", GUILayout.Width(24));
                var e = a.Arr[i];
                string v = EditorGUILayout.DelayedTextField(e.S ?? "", GUILayout.Width(260));
                if (v != e.S) { e.S = v; }
                if (GUILayout.Button("✕", GUILayout.Width(24))) { a.Arr.RemoveAt(i); break; }
                GUILayout.EndHorizontal();
            }
            if (GUILayout.Button("＋ связь", GUILayout.Width(80))) a.Arr.Add(JNode.Str(""));
        }
    }
}
