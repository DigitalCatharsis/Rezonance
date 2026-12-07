using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using Resonance.Scenario;

namespace Resonance.EditorTools
{
    /// <summary>
    /// Spec v2 §5 — creates Signalis-palette placeholder PNGs for every registry entry whose file
    /// is missing. NEVER overwrites existing art (replaced files survive regeneration).
    /// Importer: sprite mode, PPU 100, 9-slice border for scale=9slice entries.
    /// </summary>
    public static class UiPlaceholderGenerator
    {
        const string ResourcesRoot = "Assets/Rezonance/Resources/";
        const string RegistryAsset = "Assets/Rezonance/Resources/Rezonance/ui/UI_REGISTRY.json";

        [MenuItem("Rezonance/Tools/Generate UI Placeholder Art")]
        public static void Generate()
        {
            var ta = AssetDatabase.LoadAssetAtPath<TextAsset>(RegistryAsset);
            if (ta == null) { Debug.LogError("[UiPlaceholder] registry not found at " + RegistryAsset); return; }
            JsonValue root;
            try { root = JsonValue.Parse(ta.text); }
            catch (System.Exception e) { Debug.LogError("[UiPlaceholder] registry parse: " + e.Message); return; }

            int created = 0, skipped = 0;
            foreach (var e in root.GetArray("entries"))
            {
                string key = e.GetString("key");
                string file = e.GetString("file");
                if (string.IsNullOrEmpty(file)) file = "Rezonance/ui/" + key;
                string full = ResourcesRoot + file + ".png";
                if (File.Exists(full)) { skipped++; continue; }

                string type = e.GetString("type", "icon");
                int w, h; Size(type, out w, out h);
                var tex = Paint(w, h, type, e.GetString("scale", "fit") == "9slice");
                byte[] png = tex.EncodeToPNG();
                Object.DestroyImmediate(tex);

                Directory.CreateDirectory(Path.GetDirectoryName(full));
                File.WriteAllBytes(full, png);
                AssetDatabase.ImportAsset(full, ImportAssetOptions.ForceUpdate);

                var imp = AssetImporter.GetAtPath(full) as TextureImporter;
                if (imp != null)
                {
                    imp.textureType = TextureImporterType.Sprite;
                    imp.spriteImportMode = SpriteImportMode.Single;
                    imp.spritePixelsPerUnit = 100;
                    imp.mipmapEnabled = false;
                    imp.alphaIsTransparency = true;
                    if (e.GetString("scale", "fit") == "9slice")
                    {
                        int b = 12;
                        var bv = e.Get("border");
                        if (bv != null) int.TryParse(bv.ToScalarString(), out b);
                        imp.spriteBorder = new Vector4(b, b, b, b);
                    }
                    imp.SaveAndReimport();
                }
                created++;
            }
            Debug.Log("[UiPlaceholder] создано=" + created + ", уже существовало=" + skipped);
        }

        static void Size(string type, out int w, out int h)
        {
            switch (type)
            {
                case "portrait": w = 512; h = 768; break;
                case "background": w = 1024; h = 576; break;
                case "panel": w = 512; h = 512; break;
                default: w = 128; h = 128; break;
            }
        }

        static Texture2D Paint(int w, int h, string type, bool frame)
        {
            Color bg = new Color32(20, 22, 26, 255);
            Color steel = new Color32(58, 64, 72, 255);
            Color accent = new Color32(110, 36, 49, 255);
            var a = new Color[w * h];
            for (int i = 0; i < a.Length; i++) a[i] = bg;
            // рамка по периметру
            for (int x = 0; x < w; x++) { a[x] = steel; a[(h - 1) * w + x] = steel; }
            for (int y = 0; y < h; y++) { a[y * w] = steel; a[y * w + w - 1] = steel; }
            int t = Mathf.Max(4, Mathf.Min(w, h) / 6);
            // угловые засечки — «это плейсхолдер»
            for (int y = 0; y < t; y++)
                for (int x = 0; x < t; x++)
                {
                    a[y * w + x] = accent;
                    a[y * w + (w - 1 - x)] = accent;
                    a[(h - 1 - y) * w + x] = accent;
                    a[(h - 1 - y) * w + (w - 1 - x)] = accent;
                }
            if (type == "icon")
                for (int i = 4; i < Mathf.Min(w, h) - 4; i++)
                    a[i * w + i] = steel;                       // диагональ
            if (type == "portrait")
                for (int i = w / 4; i < 3 * w / 4; i++)          // «плечи»
                    a[(h - h / 6) * w + i] = steel;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.SetPixels(a);
            tex.Apply(false, false);
            return tex;
        }
    }
}
