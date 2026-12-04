using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Resonance.Scenario.EditorTools
{
    public static class DemoSceneBuilder
    {
        const string ScenePath = "Assets/Rezonance/Scenes/VN_Demo.unity";
        const string FontSource = "Assets/Rezonance/Art/fonts/arial.ttf";
        const string FontTarget = "Assets/Rezonance/Resources/Rezonance/fonts/ScenarioArial SDF.asset";

        [MenuItem("Rezonance/Scenario/Build Demo Scene")]
        public static void BuildScene()
        {
            EnsureFontAsset();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.02f, 0.03f, 0.05f);
            camGo.AddComponent<AudioListener>();

            var root = new GameObject("RezonanceScenarioDemo");
            root.AddComponent<ScenarioBootstrap>();

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(ScenePath, true)
            };
            Debug.Log("[DemoSceneBuilder] scene saved: " + ScenePath);
        }

        [MenuItem("Rezonance/Scenario/Ensure TMP Font Asset")]
        public static void EnsureFontAsset()
        {
            EnsureFontAsset(false);
        }

        [MenuItem("Rezonance/Scenario/Rebuild TMP Font Asset")]
        public static void RebuildFontAsset()
        {
            EnsureFontAsset(true);
        }

        public static void EnsureFontAsset(bool force)
        {
            var existing = AssetDatabase.LoadAssetAtPath<TMPro.TMP_FontAsset>(FontTarget);
            if (existing != null && !force && IsFontAssetHealthy(existing))
            {
                Debug.Log("[DemoSceneBuilder] font asset already present");
                return;
            }
            if (existing != null) AssetDatabase.DeleteAsset(FontTarget);

            var font = AssetDatabase.LoadAssetAtPath<Font>(FontSource);
            if (font == null)
            {
                Debug.LogError("[DemoSceneBuilder] source font missing: " + FontSource);
                return;
            }
            Directory.CreateDirectory("Assets/Rezonance/Resources/Rezonance/fonts");
            var fontAsset = TMPro.TMP_FontAsset.CreateFontAsset(
                FontSource, 0, 40, 4, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA,
                2048, 2048);
            fontAsset.atlasPopulationMode = TMPro.AtlasPopulationMode.Dynamic;
            fontAsset.name = "ScenarioArial SDF";
            BakeCyrillicGlyphs(fontAsset);
            PersistAtlas(fontAsset);
            AssetDatabase.CreateAsset(fontAsset, FontTarget);
            if (fontAsset.material != null)
            {
                fontAsset.material.name = "ScenarioArial SDF Material";
                AssetDatabase.AddObjectToAsset(fontAsset.material, fontAsset);
            }
            EditorUtility.SetDirty(fontAsset);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[DemoSceneBuilder] TMP font asset created: " + FontTarget);
        }

        static void PersistAtlas(TMPro.TMP_FontAsset fontAsset)
        {
            var runtimeTex = fontAsset.atlasTexture;
            if (runtimeTex == null) return;
            string pngPath = FontTarget.Replace(".asset", "_Atlas.png");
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

        static void BakeCyrillicGlyphs(TMPro.TMP_FontAsset fontAsset)
        {
            string chars =
                "АБВГДЕЖЗИЙКЛМНОПРСТУФХЦЧШЩЪЫЬЭЮЯ" +
                "абвгдежзийклмнопрстуфхцчшщъыьэюя" +
                "ABCDEFGHIJKLMNOPQRSTUVWXYZ" +
                "abcdefghijklmnopqrstuvwxyz" +
                "ёЁ№—–…«»\"\"''()[]{}<>/*+·,:;.!?" +
                "0123456789-=~^&@#$%\\|_`";
            fontAsset.TryAddCharacters(chars, out string unadded);
            if (!string.IsNullOrEmpty(unadded))
                Debug.LogWarning("[DemoSceneBuilder] glyphs not added: " + unadded);
            EditorUtility.SetDirty(fontAsset);
            if (fontAsset.atlasTexture != null)
                EditorUtility.SetDirty(fontAsset.atlasTexture);
        }

        static bool IsFontAssetHealthy(TMPro.TMP_FontAsset asset)
        {
            try
            {
                return asset.material != null && asset.atlasTexture != null;
            }
            catch (System.Exception)
            {
                return false;
            }
        }
    }
}
