using System.Collections.Generic;
using UnityEngine;
using Resonance.Scenario;
using Resonance.Expedition;

namespace Resonance.Art
{
    /// <summary>
    /// Spec v2 §5 — the single graphics registry for COMBAT/EXPEDITION UI.
    /// Contract:
    ///  • every visual is addressed by a stable key (UI_COMBAT_FRAME, ICON_ITEM_BANDAGE, PORTRAIT_IRENA…);
    ///  • a PNG dropped into Resources/Rezonance/ui/&lt;KEY&gt;.png is picked up with ZERO code changes
    ///    (convention lookup), the JSON registry only documents keys and points special cases
    ///    (portraits living in the novel folders, 9-slice borders);
    ///  • a missing file never breaks gameplay: the loader returns a procedural placeholder sprite.
    /// Nothing here stubs logic — it only answers "which Sprite for this key".
    /// </summary>
    public static class UiArt
    {
        public sealed class Entry
        {
            public string Key, File, Type, Purpose, Scale;
            public int Border;
        }

        const string UiFolder = "Rezonance/ui/";
        const string RegistryPath = "Rezonance/ui/UI_REGISTRY";

        static readonly Dictionary<string, Entry> _entries = new Dictionary<string, Entry>();
        static readonly Dictionary<string, Sprite> _cached = new Dictionary<string, Sprite>();
        static readonly HashSet<string> _missing = new HashSet<string>();
        static bool _tried;
        static List<string> _loadErrors = new List<string>();

        public static IReadOnlyList<string> LoadErrors => _loadErrors;
        public static IEnumerable<Entry> Entries { get { Ensure(); return _entries.Values; } }

        public static void ResetForTesting()
        {
            _tried = false; _entries.Clear(); _cached.Clear(); _missing.Clear(); _loadErrors.Clear();
        }

        static void Ensure()
        {
            if (_tried) return;
            _tried = true;
            try
            {
                var ta = Resources.Load<TextAsset>(RegistryPath);
                if (ta == null) { _loadErrors.Add("UI_REGISTRY.json not found under Resources/" + UiFolder); return; }
                var root = JsonValue.Parse(ta.text);
                var arr = root.GetArray("entries");
                if (arr == null) { _loadErrors.Add("UI_REGISTRY.json has no entries[]"); return; }
                foreach (var e in arr)
                {
                    var en = new Entry
                    {
                        Key = e.GetString("key"),
                        File = e.GetString("file"),
                        Type = e.GetString("type", "icon"),
                        Purpose = e.GetString("purpose", ""),
                        Scale = e.GetString("scale", "fit"),
                        Border = Exp.Int(e.Get("border"), 0),
                    };
                    if (string.IsNullOrEmpty(en.Key)) continue;
                    if (string.IsNullOrEmpty(en.File)) en.File = UiFolder + en.Key;
                    if (_entries.ContainsKey(en.Key)) _loadErrors.Add("duplicate registry key: " + en.Key);
                    _entries[en.Key] = en;
                }
            }
            catch (System.Exception ex) { _loadErrors.Add("UI_REGISTRY parse failed: " + ex.Message); }
        }

        public static bool Has(string key) { Ensure(); return _entries.ContainsKey(key); }

        /// <summary>Sprite for a key: registry file → convention path → procedural placeholder. Never null.</summary>
        public static Sprite Get(string key)
        {
            if (string.IsNullOrEmpty(key)) return Placeholder("__unnamed__");
            if (_cached.TryGetValue(key, out Sprite s)) return s;
            Ensure();
            Entry en; _entries.TryGetValue(key, out en);
            string file = en != null ? en.File : UiFolder + key;

            s = Resources.Load<Sprite>(file);
            if (s == null)
            {
                var tex = Resources.Load<Texture2D>(file);
                if (tex != null)
                {
                    var br = en != null && en.Scale == "9slice"
                        ? new Vector4(en.Border, en.Border, en.Border, en.Border) : Vector4.zero;
                    s = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f,
                        0u, SpriteMeshType.FullRect, br);
                }
            }
            if (s == null)
            {
                if (_missing.Add(key)) Debug.Log("[UiArt] no art for key '" + key + "' (file '" + file + "') — placeholder");
                s = Placeholder(key, en != null ? en.Type : "icon");
            }
            _cached[key] = s;
            return s;
        }

        // ---------- data-driven helpers (never invent keys the data can't produce) ----------

        /// <summary>CHAR_irena_558e72 → PORTRAIT_IRENA. Unknown ids → PORTRAIT_GENERIC.</summary>
        public static string PortraitKeyFor(string charId)
        {
            if (string.IsNullOrEmpty(charId)) return "PORTRAIT_GENERIC";
            var parts = charId.Split('_');           // CHAR_<slug>_<hash>
            if (parts.Length >= 2 && !string.IsNullOrEmpty(parts[1]))
                return "PORTRAIT_" + parts[1].ToUpperInvariant();
            return "PORTRAIT_GENERIC";
        }

        public static Sprite PortraitFor(string charId) => Get(PortraitKeyFor(charId));

        /// <summary>ITEM_BANDAGE → ICON_ITEM_BANDAGE → ICON_CAT_&lt;category&gt; → ICON_ITEM_GENERIC.</summary>
        public static Sprite ItemIcon(string itemId, string category)
        {
            if (!string.IsNullOrEmpty(itemId))
            {
                string suffix = itemId.StartsWith("ITEM_") ? itemId.Substring(5) : itemId;
                string k = "ICON_ITEM_" + suffix.ToUpperInvariant();
                Ensure();
                bool known = _entries.ContainsKey(k);
                if (known || Resources.Load<Object>(UiFolder + k) != null) return Get(k);
            }
            if (!string.IsNullOrEmpty(category))
            {
                string kc = "ICON_CAT_" + category.ToUpperInvariant();
                Ensure();
                if (_entries.ContainsKey(kc) || Resources.Load<Object>(UiFolder + kc) != null) return Get(kc);
            }
            return Get("ICON_ITEM_GENERIC");
        }

        /// <summary>STATUS_BLEED → ICON_STATUS_BLEED → ICON_STATUS_GENERIC.</summary>
        public static Sprite StatusIcon(string statusId)
        {
            if (!string.IsNullOrEmpty(statusId))
            {
                string suffix = statusId.StartsWith("STATUS_") ? statusId.Substring(7) : statusId;
                string k = "ICON_STATUS_" + suffix.ToUpperInvariant();
                Ensure();
                if (_entries.ContainsKey(k) || Resources.Load<Object>(UiFolder + k) != null) return Get(k);
            }
            return Get("ICON_STATUS_GENERIC");
        }

        /// <summary>ICON_SKILL_&lt;skillId&gt; when supplied, otherwise the shared skill icon.</summary>
        public static Sprite SkillIcon(string skillId)
        {
            if (string.IsNullOrEmpty(skillId)) return Get("ICON_SKILL_GENERIC");
            string key = "ICON_SKILL_" + skillId.ToUpperInvariant();
            Ensure();
            if (_entries.ContainsKey(key) || Resources.Load<Object>(UiFolder + key) != null) return Get(key);
            return Get("ICON_SKILL_GENERIC");
        }

        // ---------- procedural placeholder (Signalis palette, spec §4) ----------

        static readonly Dictionary<string, Sprite> _placeholders = new Dictionary<string, Sprite>();

        public static Sprite Placeholder(string key, string type = "icon")
        {
            if (_placeholders.TryGetValue(key + "|" + type, out Sprite p)) return p;
            int w = type == "portrait" ? 128 : type == "background" ? 256 : type == "panel" ? 192 : 96;
            int h = type == "portrait" ? 192 : type == "background" ? 144 : type == "panel" ? 128 : 96;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            Color bg = new Color32(20, 22, 26, 255);       // угольно-чёрный
            Color steel = new Color32(58, 64, 72, 255);    // стальной кант
            Color accent = new Color32(110, 36, 49, 255);  // приглушённый бордовый
            var px = new Color[w * h];
            for (int i = 0; i < px.Length; i++) px[i] = bg;
            for (int x = 0; x < w; x++) { px[x] = steel; px[(h - 1) * w + x] = steel; }
            for (int y = 0; y < h; y++) { px[y * w] = steel; px[y * w + w - 1] = steel; }
            int t = Mathf.Min(w, h) / 5;                    // угловые засечки = «плейсхолдер, замени меня»
            for (int y = 0; y < t; y++)
                for (int x = 0; x < t; x++)
                {
                    px[y * w + x] = accent;
                    px[y * w + (w - 1 - x)] = accent;
                    px[(h - 1 - y) * w + x] = accent;
                    px[(h - 1 - y) * w + (w - 1 - x)] = accent;
                }
            if (type == "icon")
                for (int i = 2; i < w - 2; i++)              // диагональный слэш на иконках
                    px[Mathf.Clamp(i, 0, h - 1) * w + Mathf.Clamp(i, 0, w - 1)] = steel;
            tex.SetPixels(px); tex.Apply(false, false);
            p = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
            p.name = key;
            _placeholders[key + "|" + type] = p;
            return p;
        }
    }
}
