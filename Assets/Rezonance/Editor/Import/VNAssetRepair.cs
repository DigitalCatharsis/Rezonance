// REZONANCE VN EDITOR - ScriptableObject asset repair.
// Unity resolves an .asset through the MonoScript whose class name matches the script file name. While
// VNStageOverlay and VNSpeakerMap lived in one VNOverlay.cs the importer wrote "m_Script: {fileID: 0}",
// every typed load returned null and the boot scene bound no content. When that happens the stale file is
// copied outside the project and deleted, so the seeder can rebuild it; nothing is dropped without a backup.
using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using Rezonance.VN.Core;

namespace Rezonance.VN.Import
{
    /// <summary>Self-healing for asset files whose script reference cannot be resolved.</summary>
    public static class VNAssetRepair
    {
        const string LogArea = "import";

        /// <summary>Folder (outside Assets) holding the copies of replaced asset files.</summary>
        public static string BackupFolder
        {
            get { return Path.Combine(Path.GetDirectoryName(Application.dataPath), "Backups", "vn-assets"); }
        }

        /// <summary>
        /// True when a file exists at the path but does not load as the requested type, i.e. its m_Script
        /// reference is broken rather than missing.
        /// </summary>
        public static bool IsUnresolved(string assetPath)
        {
            if (string.IsNullOrEmpty(assetPath)) return false;
            if (!File.Exists(VNImportSettings.ToAbsolute(assetPath))) return false;
            return AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(assetPath) != null;
        }

        /// <summary>Back up and delete an asset that exists but cannot be loaded as its own type.</summary>
        /// <returns>True when a file was replaced, false when there was nothing to replace.</returns>
        public static bool ReplaceUnresolvedAsset(string assetPath)
        {
            if (!IsUnresolved(assetPath)) return false;

            var backup = BackupTo(assetPath);
            var ok = AssetDatabase.DeleteAsset(assetPath);
            if (ok)
                VNLog.Warn(LogArea, "Replaced the unresolvable asset " + assetPath +
                                    " (its m_Script reference is broken); previous content saved to " + backup +
                                    ". The importer now reseeds it - re-apply hand edits from the backup if it had any.");
            else
                VNLog.Error(LogArea, "Could not delete " + assetPath + ", backup is at " + backup);
            return ok;
        }

        /// <summary>Copies the file aside under a stamped name and returns the absolute backup path.</summary>
        public static string BackupTo(string assetPath)
        {
            var absolute = VNImportSettings.ToAbsolute(assetPath);
            var folder = BackupFolder;
            if (!Directory.Exists(folder)) Directory.CreateDirectory(folder);
            var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            var target = Path.Combine(folder, Path.GetFileNameWithoutExtension(absolute) + "-" + stamp + ".asset.txt");
            File.Copy(absolute, target, true);
            return target;
        }
    }
}
