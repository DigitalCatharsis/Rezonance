// REZONANCE VN EDITOR - importer settings asset.
// Holds the source path and the switches of the markdown -> script data pipeline.
using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Rezonance.VN.Import
{
    /// <summary>Settings of the READABLE markdown importer (one asset, created on demand).</summary>
    public sealed class VNImportSettings : ScriptableObject
    {
        /// <summary>Where the default settings asset lives.</summary>
        public const string DefaultAssetPath = "Assets/Rezonance/Data/VNImportSettings.asset";

        /// <summary>
        /// Source markdown (the single text truth) relative to the project root - the copy that lives in
        /// Source/. An absolute path still resolves, but the independence self test refuses it: the build has
        /// to read a file the project carries itself, and Rezonance/Sync Act Source From Authoring Folder is
        /// the sanctioned way to refresh that copy from the desk folder.
        /// </summary>
        [Tooltip("Source markdown the importer reads. Keep it inside the project (Source/...).")]
        public string sourcePath = DefaultSourcePath;

        /// <summary>File name the importer expects inside Source/.</summary>
        public const string DefaultSourcePath = "Source/Resonance_ACT_1_Readable_V9.md";

        /// <summary>
        /// Folder the act is actually written in (the author's desk). Only the sync menu looks at it, it is
        /// per machine, and a fresh clone has it empty - nothing in the build depends on it being filled.
        /// </summary>
        [Tooltip("Authoring folder the sync menu copies the act source from. Per machine; empty means no sync.")]
        public string authoringFolder = string.Empty;

        /// <summary>
        /// Real instrument sample pack, for the voice lab only. The bank the game plays is baked into
        /// Resources/Rezonance/audio/voice, so the engine never asks for this folder. Left empty on purpose: the
        /// project now carries its own copy in SamplePack/ and <see cref="SamplePackAbsolute"/> prefers that, so
        /// this field is only the escape hatch for a pack that lives somewhere else on this machine.
        /// </summary>
        [Tooltip("Sample pack override. Empty means use the copy the project carries in SamplePack/.")]
        public string samplePackFolder = string.Empty;

        /// <summary>
        /// The pack folder inside the project. Outside Assets/ deliberately: 27 MB of mp3s Unity would otherwise
        /// try to import, name and duplicate in Library/, for a tool that reads the files straight off disk.
        /// </summary>
        public const string DefaultSamplePackPath = "SamplePack";

        /// <summary>Where the voice lab writes the wavs it wants a human to listen to.</summary>
        [Tooltip("Folder (project root relative) the voice lab writes audition wavs into.")]
        public string auditionFolder = "Audition";

        /// <summary>
        /// The pack the voice lab should read: the copy the project carries itself when it holds every family
        /// <see cref="Rezonance.VN.Presentation.VNVoiceScore.RealFamilies"/> names, otherwise the per-machine
        /// folder in <see cref="samplePackFolder"/>, otherwise nothing. The families are matched the way the bake
        /// matches them - case- and punctuation-insensitive, space equal to dash - because the pack spells
        /// "double bass" on disk and "double-bass" in its file names.
        /// </summary>
        public string SamplePackAbsolute()
        {
            var local = ToAbsolute(DefaultSamplePackPath).Replace('\\', '/');
            if (HoldsEveryFamily(local)) return local;
            return string.IsNullOrEmpty(samplePackFolder)
                ? string.Empty
                : ToAbsolute(samplePackFolder).Replace('\\', '/');
        }

        /// <summary>True when the folder exists and holds one subfolder per real family of the score.</summary>
        public static bool HoldsEveryFamily(string packRoot)
        {
            if (string.IsNullOrEmpty(packRoot) || !Directory.Exists(packRoot)) return false;
            var families = new System.Collections.Generic.List<string>();
            for (var i = 0; i < Rezonance.VN.Presentation.VNVoiceScore.RealFamilies.Length; i++)
            {
                var parts = Rezonance.VN.Presentation.VNVoiceScore.RealFamilies[i].Split(':');
                if (parts.Length == 2 && !string.IsNullOrEmpty(parts[1])) families.Add(parts[1]);
            }
            if (families.Count == 0) return false;

            var dirs = Directory.GetDirectories(packRoot);
            for (var f = 0; f < families.Count; f++)
            {
                var want = PackName(families[f]);
                var found = false;
                for (var d = 0; d < dirs.Length; d++)
                    if (PackName(Path.GetFileName(dirs[d])) == want) { found = true; break; }
                if (!found) return false;
            }
            return true;
        }

        /// <summary>Pack folder spelling of a family name: lower case, dash and space the same.</summary>
        static string PackName(string value)
        {
            var sb = new System.Text.StringBuilder(value.Length);
            for (var i = 0; i < value.Length; i++)
            {
                var c = char.ToLowerInvariant(value[i]);
                sb.Append(c == '-' ? ' ' : c);
            }
            return sb.ToString();
        }

        /// <summary>Act id used as the first id segment: "act1".</summary>
        public string actId = "act1";

        /// <summary>Resources root for runtime loadable artifacts.</summary>
        public string outputFolder = "Assets/Rezonance/Resources/Rezonance";

        /// <summary>Non-Resources folder for the hand-authored overlay / speaker map / bindings.</summary>
        public string dataFolder = "Assets/Rezonance/Data";

        /// <summary>Folder of the validation report.</summary>
        public string reportsFolder = "Assets/Rezonance/Reports";

        /// <summary>Generate flat colour placeholder backdrops and portraits.</summary>
        public bool generatePlaceholderArt = true;

        /// <summary>Regenerate placeholder PNGs that already exist.</summary>
        public bool overwritePlaceholderArt = false;

        /// <summary>Generate the TMP font assets from the system Arial pair.</summary>
        public bool generateFontAssets = true;

        /// <summary>
        /// Conditional nodes without a binding get "true" instead of an empty expression, so nothing is
        /// silently skipped before the bindings are authored. Turn off once every condition is bound.
        /// </summary>
        public bool unboundConditionalsDefaultTrue = true;

        /// <summary>
        /// The Editor's standing rule: an option that asks something hands the same menu back after the answer,
        /// so reading a reply is not spending the scene's next beat. An author bracket or a Menu Binder tick
        /// always outranks it, and switching this off only removes the guesses - it never moves a marked option.
        /// </summary>
        public bool questionsReturnToMenu = true;

        /// <summary>Prefix of backdrop asset keys.</summary>
        public string backdropPrefix = "bg_";

        /// <summary>Prefix of portrait asset keys.</summary>
        public string portraitPrefix = "por_";

        /// <summary>Sampling size of generated TMP atlases.</summary>
        public int fontSamplePointSize = 90;

        /// <summary>Atlas edge of generated TMP fonts.</summary>
        public int fontAtlasSize = 2048;

        public string DataJsonPath => outputFolder + "/data/" + actId + ".json";
        public string RuCsvPath => outputFolder + "/l10n/ru.csv";
        public string EnCsvPath => outputFolder + "/l10n/en.csv";
        public string UiCsvPath => outputFolder + "/l10n/ui.csv";
        public string BackdropFolder => outputFolder + "/art/bg";
        public string PortraitFolder => outputFolder + "/art/por";
        public string StageOverlayPath => dataFolder + "/VNStageOverlay.asset";
        public string SpeakerMapPath => dataFolder + "/VNSpeakerMap.asset";
        public string CharacterRosterPath => dataFolder + "/VNCharacterRoster.asset";
        public string ConditionBindingsPath => dataFolder + "/VNConditionBindings.json";
        public string MenuBindingsPath => dataFolder + "/VNMenuBindings.json";
        public string ReportPath => reportsFolder + "/vn_import_report.md";
        public string FingerprintPath => reportsFolder + "/act1_json_fingerprint.txt";

        /// <summary>Finds the settings asset, creates a default one when missing.</summary>
        public static VNImportSettings LoadOrCreate()
        {
            var found = AssetDatabase.FindAssets("t:VNImportSettings");
            if (found != null && found.Length > 0)
            {
                var path = AssetDatabase.GUIDToAssetPath(found[0]);
                var asset = AssetDatabase.LoadAssetAtPath<VNImportSettings>(path);
                if (asset != null) return asset;
            }

            EnsureFolder(StripAssetPrefix(ParentFolder(DefaultAssetPath)));
            var created = CreateInstance<VNImportSettings>();
            created.name = "VNImportSettings";
            AssetDatabase.CreateAsset(created, DefaultAssetPath);
            AssetDatabase.SaveAssets();
            return created;
        }

        /// <summary>Creates the asset explicitly from the menu.</summary>
        [MenuItem("Rezonance/Create Import Settings")]
        public static void MenuCreateSettings()
        {
            var settings = LoadOrCreate();
            Selection.activeObject = settings;
            EditorGUIUtility.PingObject(settings);
        }

        /// <summary>Directory.CreateDirectory for every artifact folder of this settings set.</summary>
        public void EnsureFolders()
        {
            EnsureFolder(StripAssetPrefix(outputFolder + "/data"));
            EnsureFolder(StripAssetPrefix(outputFolder + "/l10n"));
            EnsureFolder(StripAssetPrefix(outputFolder + "/art/bg"));
            EnsureFolder(StripAssetPrefix(outputFolder + "/art/por"));
            EnsureFolder(StripAssetPrefix(outputFolder + "/audio/music"));
            EnsureFolder(StripAssetPrefix(outputFolder + "/audio/ambience"));
            EnsureFolder(StripAssetPrefix(outputFolder + "/audio/sfx"));
            EnsureFolder(StripAssetPrefix(outputFolder + "/audio/voice"));
            EnsureFolder(StripAssetPrefix(dataFolder));
            EnsureFolder(StripAssetPrefix(reportsFolder));
        }

        /// <summary>Creates a project folder if it is not there yet.</summary>
        public static void EnsureFolder(string projectRelativeFolder)
        {
            if (string.IsNullOrEmpty(projectRelativeFolder)) return;
            var full = ToAbsolute(projectRelativeFolder);
            if (!Directory.Exists(full)) Directory.CreateDirectory(full);
            EnsureAssetFolder(projectRelativeFolder);
        }

        /// <summary>
        /// Registers a project folder with the AssetDatabase segment by segment. Plain Directory.CreateDirectory
        /// leaves the database ignorant until the next refresh, and CreateAsset then fails with a bare
        /// "Creating asset at path ... failed".
        /// </summary>
        public static void EnsureAssetFolder(string projectRelativeFolder)
        {
            if (string.IsNullOrEmpty(projectRelativeFolder)) return;
            var normalized = projectRelativeFolder.Replace('\\', '/').TrimEnd('/');
            if (!normalized.StartsWith("Assets", StringComparison.Ordinal)) return;
            if (AssetDatabase.IsValidFolder(normalized)) return;

            var parts = normalized.Split('/');
            var parent = parts[0];
            for (var i = 1; i < parts.Length; i++)
            {
                var path = parent + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(path))
                {
                    if (string.IsNullOrEmpty(AssetDatabase.CreateFolder(parent, parts[i]))) return;
                }
                parent = path;
            }
        }

        /// <summary>
        /// Absolute root of the Unity project - the folder that holds Assets/. The non-asset halves of the
        /// pipeline (Source/, Docs/, Tools/) sit here, deliberately outside the AssetDatabase so a 15 MB
        /// document never gets imported as an art asset.
        /// </summary>
        public static string ProjectRoot
        {
            get
            {
                var data = Application.dataPath.Replace('\\', '/').TrimEnd('/');
                var parent = Directory.GetParent(data);
                return parent == null ? data : parent.FullName.Replace('\\', '/');
            }
        }

        /// <summary>
        /// Turns "Assets/..." into a full file system path. Application.dataPath is the anchor, not the current
        /// directory, so the tool works no matter which folder launched Unity. Anything else that is not rooted
        /// is taken relative to the project root, which is how Source/ and Docs/ are addressed.
        /// </summary>
        public static string ToAbsolute(string projectRelative)
        {
            if (string.IsNullOrEmpty(projectRelative)) return projectRelative;
            if (Path.IsPathRooted(projectRelative)) return projectRelative;

            var normalized = projectRelative.Replace('\\', '/').TrimStart('/');
            string root;
            if (normalized.StartsWith("Assets/", StringComparison.Ordinal))
                root = Application.dataPath.Replace('\\', '/') + normalized.Substring("Assets".Length);
            else if (normalized == "Assets")
                root = Application.dataPath.Replace('\\', '/');
            else
                root = ProjectRoot + "/" + normalized;
            return root.Replace('/', Path.DirectorySeparatorChar);
        }

        /// <summary>
        /// Project-relative spelling of a path when it lies inside the project, otherwise the input unchanged.
        /// Settings like this asset store relative paths so a move of the project does not invalidate them.
        /// </summary>
        public static string ToProjectRelative(string anyPath)
        {
            if (string.IsNullOrEmpty(anyPath)) return string.Empty;
            var normalized = anyPath.Replace('\\', '/');
            if (!Path.IsPathRooted(normalized)) return normalized.TrimStart('/');

            var root = ProjectRoot.TrimEnd('/');
            if (normalized.StartsWith(root + "/", StringComparison.OrdinalIgnoreCase))
                return normalized.Substring(root.Length + 1);
            return normalized;
        }

        /// <summary>True when the path resolves to a file the project carries itself.</summary>
        public static bool IsInsideProject(string anyPath)
        {
            var relative = ToProjectRelative(anyPath);
            if (string.IsNullOrEmpty(relative)) return false;
            if (Path.IsPathRooted(relative)) return false;
            var full = Path.GetFullPath(ToAbsolute(relative)).Replace('\\', '/');
            var root = ProjectRoot.TrimEnd('/');
            return full.StartsWith(root + "/", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Folder part of an "Assets/.../Name.ext" path, slashes normalized.</summary>
        public static string ParentFolder(string projectPath)
        {
            if (string.IsNullOrEmpty(projectPath)) return string.Empty;
            var normalized = projectPath.Replace('\\', '/');
            var cut = normalized.LastIndexOf('/');
            return cut <= 0 ? normalized : normalized.Substring(0, cut);
        }

        static string StripAssetPrefix(string folder)
        {
            return folder.Replace('\\', '/').TrimEnd('/');
        }
    }
}
