// REZONANCE VN EDITOR - TMP font asset generator.
// Builds the Cyrillic capable TMP font assets and stores them in Assets/Rezonance/Art/fonts.
// A TMP font asset is only useful if its atlas already carries the glyphs the text uses: the first version of
// this tool called CreateFontAsset(fontFilePath, ...), which produced an asset with an EMPTY character table and
// no source font reference, so every Cyrillic letter rendered as a blank box. This version copies the source
// truetype into the project (so the reference survives), bakes the character set of the generated text tables
// into the atlas, and leaves the asset in Static population mode - a build then never needs the truetype at
// runtime. Only overloads that exist in com.unity.ugui 2.6 are called.
// Every failure becomes a note in the import report instead of an exception - the project has to compile and
// run even when the fonts are missing.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Rezonance.VN.Core;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore;
using UnityEngine.TextCore.LowLevel;

namespace Rezonance.VN.Import
{
    /// <summary>Generates the two TMP font assets (regular + bold) of the project.</summary>
    public static class VNFontGenerator
    {
        const string LogArea = "fonts";
        const int AtlasPadding = 9;

        /// <summary>Where the generated assets live (ARCHITECTURE.md section 3 lists Art/fonts).</summary>
        public const string FontFolder = "Assets/Rezonance/Art/fonts";

        /// <summary>
        /// Sampling size that lets the full Cyrillic + Latin set live in one 2048 atlas. TMP's own default of
        /// 90 pt is sized for the Latin set alone and would overflow into a second atlas.
        /// </summary>
        public const int RecommendedSamplePointSize = 48;

        static readonly string[] SystemFontDirs =
        {
            "C:/Windows/Fonts"
        };

        /// <summary>Rezonance menu entry: force rebuild of both font assets.</summary>
        [MenuItem("Rezonance/Tools/Generate TMP Font Assets (Arial)")]
        public static void MenuGenerate()
        {
            var notes = new List<string>();
            Generate(VNImportSettings.LoadOrCreate(), notes, true);
            for (var i = 0; i < notes.Count; i++) VNLog.Info(LogArea, notes[i]);
        }

        /// <summary>
        /// Creates RezonanceArial.asset and RezonanceArial-Bold.asset. Existing assets are kept unless
        /// forceOverwrite is set or their atlas carries no glyph at all, so a reimport never throws away hand
        /// tuned atlas settings and never keeps a broken asset either.
        /// </summary>
        public static void Generate(VNImportSettings settings, List<string> notes, bool forceOverwrite = false)
        {
            if (settings == null) settings = VNImportSettings.LoadOrCreate();
            if (notes == null) notes = new List<string>();

            VNImportSettings.EnsureFolder(FontFolder);

            if (TMP_Settings.instance == null)
                notes.Add("TMP Settings.instance is null: import the TMP Essential Resources if the assets below fail");

            try
            {
                UnityEngine.TextCore.LowLevel.FontEngine.InitializeFontEngine();
            }
            catch (Exception e)
            {
                notes.Add("FontEngine.InitializeFontEngine threw " + e.Message);
            }

            var pointSize = settings.fontSamplePointSize > 0 ? settings.fontSamplePointSize : RecommendedSamplePointSize;
            if (pointSize > RecommendedSamplePointSize)
            {
                notes.Add("sampling size lowered from " + Num(pointSize) + " to " + Num(RecommendedSamplePointSize) +
                          " pt: the Cyrillic + Latin set needs one atlas, not two");
                pointSize = RecommendedSamplePointSize;
                settings.fontSamplePointSize = pointSize;
                EditorUtility.SetDirty(settings);
            }
            var atlas = RoundUpToPowerOfTwo(settings.fontAtlasSize > 0 ? settings.fontAtlasSize : 2048);

            var wanted = CollectCharacters(settings, notes);
            GenerateOne(settings, notes, "RezonanceArial", "arial.ttf", "Arial", "Regular", pointSize, atlas,
                        forceOverwrite, wanted.All, wanted.FromText);
            GenerateOne(settings, notes, "RezonanceArial-Bold", "arialbd.ttf", "Arial", "Bold", pointSize, atlas,
                        forceOverwrite, wanted.All, wanted.FromText);

            if (notes.Count == 0) notes.Add("font assets already present, nothing rebuilt");
        }

        /// <summary>The glyph set to bake, split by where the demand came from.</summary>
        public sealed class GlyphSet
        {
            /// <summary>Everything the asset is asked to carry: the text tables plus the fixed UI ranges.</summary>
            public uint[] All = new uint[0];
            /// <summary>Only what the generated text tables actually contain - a gap here is a real problem.</summary>
            public uint[] FromText = new uint[0];
        }

        static void GenerateOne(VNImportSettings settings, List<string> notes, string assetName, string ttfName,
                                string familyName, string styleName, int pointSize, int atlasSize,
                                bool forceOverwrite, uint[] wanted, uint[] fromText)
        {
            var assetPath = FontFolder + "/" + assetName + ".asset";
            var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(assetPath);
            if (existing != null && !forceOverwrite && IsUsable(existing))
            {
                notes.Add(assetName + ": kept the existing asset (" + Num(existing.characterTable.Count) +
                          " glyphs, " + assetPath + ")");
                return;
            }
            if (existing != null && !forceOverwrite)
                notes.Add(assetName + ": the saved asset is incomplete (" + WhyUnusable(existing) + "), rebuilding it");

            TMP_FontAsset asset = null;
            var route = new StringBuilder();
            var sourceFont = EnsureProjectFont(ttfName, notes, assetName);

            if (sourceFont != null)
            {
                try
                {
                    // Dynamic first: glyphs are rasterized into the atlas on demand, which is what
                    // TryAddCharacters needs. The mode is flipped to Static once the set is baked.
                    asset = TMP_FontAsset.CreateFontAsset(sourceFont, pointSize, AtlasPadding,
                        GlyphRenderMode.SDFAA, atlasSize, atlasSize, AtlasPopulationMode.Dynamic, true);
                    if (asset != null) route.Append("font file ").Append(ttfName);
                }
                catch (Exception e)
                {
                    notes.Add(assetName + ": CreateFontAsset(Font) threw " + e.Message);
                }
            }

            if (asset == null)
            {
                try
                {
                    asset = TMP_FontAsset.CreateFontAsset(familyName, styleName, pointSize);
                    if (asset != null) route.Append("system font ").Append(familyName).Append('/').Append(styleName);
                }
                catch (Exception e)
                {
                    notes.Add(assetName + ": CreateFontAsset(family, style) threw " + e.Message);
                }
            }

            if (asset == null)
            {
                notes.Add(assetName + ": NO FONT ASSET GENERATED - the UI falls back to the project default TMP font");
                VNLog.Warn(LogArea, "Could not build the TMP font asset " + assetName + " from " + ttfName);
                return;
            }

            try
            {
                asset.name = assetName;
                uint[] missing;
                var added = 0;
                var gapsInText = string.Empty;
                try
                {
                    asset.TryAddCharacters(wanted, out missing, true);
                    added = asset.characterTable == null ? 0 : asset.characterTable.Count;
                    if (missing != null && missing.Length > 0)
                    {
                        // Glyphs the UI ranges asked for but Arial never had are a note; glyphs the story text
                        // uses are a defect, because that letter would render as an empty box.
                        var text = Intersect(missing, fromText);
                        route.Append(", ").Append(Num(missing.Length)).Append(" requested glyphs absent from ")
                             .Append(ttfName).Append(" (")
                             .Append(Describe(missing, 12)).Append(")");
                        if (text.Length > 0) gapsInText = " - MISSING FROM THE STORY TEXT: " + Describe(text, 12);
                    }
                }
                catch (Exception e)
                {
                    notes.Add(assetName + ": TryAddCharacters threw " + e.Message);
                }

                // A build has no truetype to rasterize from, so the atlas has to be the whole story.
                asset.atlasPopulationMode = AtlasPopulationMode.Static;

                // CreateAsset replaces the file in place and keeps its GUID, so the scene reference to the font
                // survives a rebuild; deleting first would hand the asset a new GUID and leave every reference missing.
                try
                {
                    AssetDatabase.CreateAsset(asset, assetPath);
                }
                catch (Exception first)
                {
                    notes.Add(assetName + ": CreateAsset threw " + first.Message + ", retrying after a delete");
                    AssetDatabase.DeleteAsset(assetPath);
                    AssetDatabase.CreateAsset(asset, assetPath);
                }

                // CreateFontAsset leaves the atlas texture and its material as free standing objects in memory:
                // only TMP's own creator window adds them as sub assets. Without that step the saved file gets
                // m_Material: {fileID: 0} and m_AtlasTextures: [{fileID: 0}], which Unity reports as
                // "The Font Atlas Texture of the Font Asset X is missing" and every string on screen renders blank.
                var attached = AttachAtlasSubAssets(asset, assetName);
                EditorUtility.SetDirty(asset);
                AssetDatabase.SaveAssets();

                notes.Add(assetName + ": " + route + ", " + Num(pointSize) + " pt, atlas " + Num(atlasSize) +
                          " px, SDFAA, Static, " + Num(added) + " glyphs baked, " + Num(attached) +
                          " atlas sub asset(s) saved" + gapsInText);
                if (added == 0)
                    VNLog.Error(LogArea, assetName + " has an empty character table - Cyrillic text will not render");
                if (attached == 0)
                    VNLog.Error(LogArea, assetName + " has no atlas texture or material sub asset - text will not render");
            }
            catch (Exception e)
            {
                notes.Add(assetName + ": CreateAsset failed - " + e.Message);
                VNLog.Warn(LogArea, "Could not save the TMP font asset " + assetPath + ": " + e.Message);
            }
        }

        /// <summary>
        /// Makes the truetype an asset of this project. CreateFontAsset keeps a reference to the Font object,
        /// and a reference to C:/Windows/Fonts is null in a player build, which is what left the first version
        /// of the asset unable to draw anything. Arial is shipped as a placeholder only: see the licence note.
        /// </summary>
        static Font EnsureProjectFont(string ttfName, List<string> notes, string assetName)
        {
            var projectPath = FontFolder + "/" + ttfName;
            var projectFull = VNImportSettings.ToAbsolute(projectPath);
            if (!File.Exists(projectFull))
            {
                var systemPath = FindFontFile(ttfName);
                if (systemPath == null)
                {
                    notes.Add(assetName + ": " + ttfName + " was not found in the system font folders");
                    return null;
                }
                try
                {
                    File.Copy(systemPath, projectFull, true);
                    AssetDatabase.ImportAsset(projectPath, ImportAssetOptions.ForceSynchronousImport);
                    notes.Add(assetName + ": copied " + ttfName + " into " + FontFolder +
                              " (placeholder: replace with a font whose licence covers redistribution before shipping)");
                }
                catch (Exception e)
                {
                    notes.Add(assetName + ": could not copy " + ttfName + " - " + e.Message);
                    return null;
                }
            }
            var font = AssetDatabase.LoadAssetAtPath<Font>(projectPath);
            if (font == null) notes.Add(assetName + ": " + projectPath + " did not import as a Font asset");
            return font;
        }

        /// <summary>Every character the generated text tables can contain, plus the fixed ranges the UI draws.</summary>
        public static GlyphSet CollectCharacters(VNImportSettings settings, List<string> notes)
        {
            var fromText = new HashSet<uint>();
            var read = 0;
            if (settings != null)
            {
                read += AddFile(fromText, settings.RuCsvPath);
                read += AddFile(fromText, settings.EnCsvPath);
                read += AddFile(fromText, settings.UiCsvPath);
            }
            if (read == 0 && notes != null)
                notes.Add("fonts: no text tables were readable, the fixed Latin + Cyrillic ranges were baked only");
            else if (read > 0 && notes != null)
                notes.Add("fonts: character set also collected from " + Num(read) + " generated text table(s)");

            var set = new HashSet<uint>(fromText);
            AddRange(set, 0x0020, 0x007E);   // Basic Latin
            AddRange(set, 0x00A0, 0x00FF);   // Latin-1 supplement (accented names)
            AddRange(set, 0x0400, 0x045F);   // Cyrillic, Ё and Ukrainian letterforms included
            AddRange(set, 0x0490, 0x0491);   // ґ Г (used by a couple of names)
            AddRange(set, 0x2000, 0x2010);   // dashes and spaces
            AddRange(set, 0x2013, 0x201E);   // en/em dash, quotes
            AddRange(set, 0x2022, 0x2026);   // bullets, ellipsis
            AddRange(set, 0x2039, 0x203A);   // single guillemets
            AddRange(set, 0x2116, 0x2116);   // numero sign
            AddRange(set, 0x25A0, 0x25A1);   // UI squares
            AddRange(set, 0x25B6, 0x25B6);   // play triangle
            AddRange(set, 0x25C0, 0x25C0);
            AddRange(set, 0x2713, 0x2713);   // check mark
            AddRange(set, 0x2715, 0x2715);   // close mark

            var result = new GlyphSet();
            result.All = Sorted(set);
            result.FromText = Sorted(fromText);
            return result;
        }

        static uint[] Sorted(HashSet<uint> set)
        {
            var list = new List<uint>(set);
            list.Sort();
            return list.ToArray();
        }

        /// <summary>The code points that are both missing from the font and used by the story text.</summary>
        static uint[] Intersect(uint[] missing, uint[] fromText)
        {
            if (missing == null || missing.Length == 0 || fromText == null || fromText.Length == 0)
                return new uint[0];
            var set = new HashSet<uint>();
            for (var i = 0; i < missing.Length; i++) set.Add(missing[i]);
            var hits = new List<uint>();
            for (var i = 0; i < fromText.Length; i++)
                if (set.Contains(fromText[i])) hits.Add(fromText[i]);
            return hits.ToArray();
        }

        static void AddRange(HashSet<uint> set, uint from, uint to)
        {
            for (var c = from; c <= to; c++) set.Add(c);
        }

        static int AddFile(HashSet<uint> set, string path)
        {
            if (string.IsNullOrEmpty(path)) return 0;
            try
            {
                var full = VNImportSettings.ToAbsolute(path);
                if (!File.Exists(full)) return 0;
                AddText(set, File.ReadAllText(full));
                return 1;
            }
            catch (Exception e)
            {
                VNLog.Warn(LogArea, "Could not read " + path + " for the glyph set: " + e.Message);
                return 0;
            }
        }

        /// <summary>Adds every code point of a string, surrogate pairs folded into one value.</summary>
        public static void AddText(HashSet<uint> set, string text)
        {
            if (string.IsNullOrEmpty(text) || set == null) return;
            for (var i = 0; i < text.Length; i++)
            {
                var c = text[i];
                if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                {
                    var pair = (uint)(0x10000 + (((uint)c - 0xD800) << 10) + ((uint)text[i + 1] - 0xDC00));
                    set.Add(pair);
                    i++;
                    continue;
                }
                if (char.IsControl(c)) continue;
                set.Add(c);
            }
        }

        static string Describe(uint[] codePoints, int limit)
        {
            var sb = new StringBuilder();
            for (var i = 0; i < codePoints.Length && i < limit; i++)
            {
                if (i > 0) sb.Append(' ');
                sb.Append("U+").Append(codePoints[i].ToString("X4", CultureInfo.InvariantCulture));
            }
            if (codePoints.Length > limit) sb.Append(" ...");
            return sb.ToString();
        }

        /// <summary>Finds a system truetype file, project copy first so a non Windows box can still ship one.</summary>
        public static string FindFontFile(string ttfName)
        {
            var local = FontFolder + "/" + ttfName;
            if (File.Exists(VNImportSettings.ToAbsolute(local))) return VNImportSettings.ToAbsolute(local);
            for (var i = 0; i < SystemFontDirs.Length; i++)
            {
                var candidate = Path.Combine(SystemFontDirs[i], ttfName);
                if (File.Exists(candidate)) return candidate;
            }
            return null;
        }

        static int RoundUpToPowerOfTwo(int value)
        {
            var result = 64;
            while (result < value && result < 8192) result *= 2;
            return result;
        }

        /// <summary>True when the asset can actually draw: a character table, an atlas texture and a material.</summary>
        public static bool IsUsable(TMP_FontAsset asset)
        {
            return FirstProblem(asset) == null;
        }

        static string WhyUnusable(TMP_FontAsset asset)
        {
            var problem = FirstProblem(asset);
            return problem == null ? "ok" : problem;
        }

        static string FirstProblem(TMP_FontAsset asset)
        {
            if (asset == null) return "no asset";
            if (asset.characterTable == null || asset.characterTable.Count == 0) return "empty character table";
            if (asset.atlasTextures == null || asset.atlasTextures.Length == 0 || asset.atlasTextures[0] == null)
                return "no atlas texture";
            if (asset.material == null) return "no atlas material";
            return null;
        }

        /// <summary>
        /// Adds the atlas textures and the material that CreateFontAsset left in memory as sub assets of the saved
        /// font asset. Returns how many objects were attached - zero means the asset cannot render.
        /// </summary>
        static int AttachAtlasSubAssets(TMP_FontAsset asset, string assetName)
        {
            if (asset == null) return 0;
            var attached = 0;

            var textures = asset.atlasTextures;
            if (textures != null)
            {
                for (var i = 0; i < textures.Length; i++)
                {
                    var tex = textures[i];
                    if (tex == null || EditorUtility.IsPersistent(tex)) continue;
                    if (string.IsNullOrEmpty(tex.name)) tex.name = assetName + " Atlas";
                    AssetDatabase.AddObjectToAsset(tex, asset);
                    attached++;
                }
            }

            var mat = asset.material;
            if (mat != null && !EditorUtility.IsPersistent(mat))
            {
                if (string.IsNullOrEmpty(mat.name)) mat.name = assetName + " Material";
                AssetDatabase.AddObjectToAsset(mat, asset);
                attached++;
            }
            return attached;
        }

        static string Num(int value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }
    }
}
