using System.IO;
using UnityEditor;
using UnityEngine;

namespace Resonance.Scenario.EditorTools
{
    /// <summary>
    /// Обеспечивает fallback TMP-шрифт для символов интерфейса (▮ ◀ ▶ ✓ ✕ ⚠ …),
    /// которых нет в Arial. Заменяемый: реальный символ подставляется заменой ttf.
    /// </summary>
    public static class FontFallbackBuilder
    {
        const string SourceTtf = "C:/Windows/Fonts/seguisym.ttf";
        const string AssetTtf = "Assets/Rezonance/Art/fonts/seguisym.ttf";
        const string TargetAsset = "Assets/Rezonance/Resources/Rezonance/fonts/ScenarioSymbol SDF.asset";
        const string PrimaryAsset = "Assets/Rezonance/Resources/Rezonance/fonts/ScenarioArial SDF.asset";

        [MenuItem("Rezonance/Scenario/Ensure Symbol Fallback Font")]
        public static void Ensure()
        {
            if (!File.Exists(AssetTtf))
            {
                if (!File.Exists(SourceTtf))
                {
                    Debug.LogError("[FontFallbackBuilder] source missing: " + SourceTtf);
                    return;
                }
                Directory.CreateDirectory("Assets/Rezonance/Art/fonts");
                File.Copy(SourceTtf, AssetTtf);
                AssetDatabase.ImportAsset(AssetTtf);
            }

            var symbol = AssetDatabase.LoadAssetAtPath<TMPro.TMP_FontAsset>(TargetAsset);
            if (symbol == null)
            {
                symbol = TMPro.TMP_FontAsset.CreateFontAsset(
                    AssetTtf, 0, 40, 4, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA,
                    1024, 1024);
                symbol.atlasPopulationMode = TMPro.AtlasPopulationMode.Dynamic;
                symbol.name = "ScenarioSymbol SDF";
                Bake(symbol);
                PersistAtlas(symbol, TargetAsset);
                AssetDatabase.CreateAsset(symbol, TargetAsset);
                if (symbol.material != null)
                {
                    symbol.material.name = "ScenarioSymbol SDF Material";
                    AssetDatabase.AddObjectToAsset(symbol.material, symbol);
                }
                Debug.Log("[FontFallbackBuilder] created " + TargetAsset);
            }

            var primary = AssetDatabase.LoadAssetAtPath<TMPro.TMP_FontAsset>(PrimaryAsset);
            if (primary == null)
            {
                Debug.LogError("[FontFallbackBuilder] primary font missing: " + PrimaryAsset);
                return;
            }
            primary.fallbackFontAssetTable ??= new System.Collections.Generic.List<TMPro.TMP_FontAsset>();
            if (!primary.fallbackFontAssetTable.Contains(symbol))
            {
                primary.fallbackFontAssetTable.Add(symbol);
                EditorUtility.SetDirty(primary);
                AssetDatabase.SaveAssets();
                Debug.Log("[FontFallbackBuilder] fallback linked to " + primary.name);
            }

            var have = new System.Collections.Generic.HashSet<uint>();
            if (symbol.characterLookupTable != null)
                foreach (var kv in symbol.characterLookupTable) have.Add(kv.Key);
            int[] probe = { 0x25AE, 0x25AF, 0x25B6, 0x25B8, 0x25C0, 0x25C2, 0x25C6, 0x25CB,
                            0x25CE, 0x25E6, 0x2605, 0x2694, 0x26A0, 0x26D4, 0x2713, 0x2714,
                            0x2715, 0x2718, 0x2190, 0x21BA, 0x00A7 };
            var missing = new System.Text.StringBuilder();
            foreach (int cp in probe)
                if (!have.Contains((uint)cp)) missing.Append(cp.ToString("X4") + " ");
            Debug.Log(missing.Length == 0
                ? "[FontFallbackBuilder] all probe glyphs resolvable in fallback"
                : "[FontFallbackBuilder] still missing in fallback: " + missing);
        }

        static void Bake(TMPro.TMP_FontAsset symbol)
        {
            string chars = "▢▣▮▯▲▶▸▾◀◂◄◆○◎●◦★☆⚔⚠⛔✓✔✕✖✗✘←↑→↓↺↻§";
            symbol.TryAddCharacters(chars, out string unadded);
            if (!string.IsNullOrEmpty(unadded))
                Debug.LogWarning("[FontFallbackBuilder] glyphs not added: " + unadded);
            EditorUtility.SetDirty(symbol);
            if (symbol.atlasTexture != null)
                EditorUtility.SetDirty(symbol.atlasTexture);
        }

        static void PersistAtlas(TMPro.TMP_FontAsset fontAsset, string assetPath)
        {
            var runtimeTex = fontAsset.atlasTexture;
            if (runtimeTex == null) return;
            string pngPath = assetPath.Replace(".asset", "_Atlas.png");
            File.WriteAllBytes(pngPath, runtimeTex.EncodeToPNG());
            AssetDatabase.ImportAsset(pngPath);
            var importer = AssetImporter.GetAtPath(pngPath) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = true;
                importer.mipmapEnabled = false;
                importer.filterMode = FilterMode.Bilinear;
                importer.isReadable = true;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }
            var imported = AssetDatabase.LoadAssetAtPath<Texture2D>(pngPath);
            var fld = typeof(TMPro.TMP_FontAsset).GetField(
                "m_AtlasTextures", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (fld != null && imported != null)
            {
                var arr = (Texture2D[])fld.GetValue(fontAsset);
                arr[0] = imported;
                fld.SetValue(fontAsset, arr);
            }
            if (fontAsset.material != null)
            {
                fontAsset.material.mainTexture = imported;
                EditorUtility.SetDirty(fontAsset.material);
            }
            Object.DestroyImmediate(runtimeTex);
            EditorUtility.SetDirty(fontAsset);
        }

        [MenuItem("Rezonance/Scenario/Rebuild Symbol Fallback Font")]
        public static void Rebuild()
        {
            if (AssetDatabase.LoadAssetAtPath<TMPro.TMP_FontAsset>(TargetAsset) != null)
                AssetDatabase.DeleteAsset(TargetAsset);
            Ensure();
        }
    }
}
