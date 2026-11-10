// REZONANCE VN EDITOR - boot scene builder.
// Creates Assets/Rezonance/Scenes/VN_Boot.unity with one "VN_Game" object holding GameBootstrap,
// assigns the hand authored overlay/speaker-map assets and the Cyrillic font, and registers the scene
// in the build settings. Re-running it refreshes the references instead of duplicating the object.
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using TMPro;
using Rezonance.VN.Bootstrap;
using Rezonance.VN.Core;
using Rezonance.VN.Import;

namespace Rezonance.VN.EditorTools
{
    /// <summary>Menu driven creation and repair of the VN boot scene.</summary>
    public static class VNBootSceneBuilder
    {
        /// <summary>Project path of the boot scene.</summary>
        public const string ScenePath = "Assets/Rezonance/Scenes/VN_Boot.unity";

        /// <summary>Name of the composition root object.</summary>
        public const string RootObjectName = "VN_Game";

        private const string LogArea = "boot-scene";

        /// <summary>Rezonance/Build VN_Boot Scene - title screen first.</summary>
        [MenuItem("Rezonance/Build VN_Boot Scene")]
        public static void MenuBuild()
        {
            Build(false);
        }

        /// <summary>Rezonance/Build VN_Boot Scene (Autostart Act) - jump straight into Act I for quick checks.</summary>
        [MenuItem("Rezonance/Build VN_Boot Scene (Autostart Act)")]
        public static void MenuBuildAutostart()
        {
            Build(true);
        }

        /// <summary>Creates or refreshes the boot scene and returns the composition root object.</summary>
        public static GameObject Build(bool autostartAct)
        {
            var scene = OpenOrCreateScene();
            if (scene.IsValid() == false) return null;

            var root = GameObject.Find(RootObjectName);
            if (root == null)
            {
                root = new GameObject(RootObjectName);
                SceneManager.MoveGameObjectToScene(root, scene);
            }
            var boot = root.GetComponent<GameBootstrap>();
            if (boot == null) boot = root.AddComponent<GameBootstrap>();

            var settings = VNImportSettings.LoadOrCreate();
            var overlay = AssetDatabase.LoadAssetAtPath<VNStageOverlay>(settings.StageOverlayPath);
            var map = AssetDatabase.LoadAssetAtPath<VNSpeakerMap>(settings.SpeakerMapPath);
            var roster = AssetDatabase.LoadAssetAtPath<VNCharacterRoster>(settings.CharacterRosterPath);
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(VNFontGenerator.FontFolder + "/RezonanceArial.asset");

            var so = new SerializedObject(boot);
            so.FindProperty("actId").stringValue = settings.actId;
            so.FindProperty("stageOverlay").objectReferenceValue = overlay;
            so.FindProperty("speakerMap").objectReferenceValue = map;
            so.FindProperty("characterRoster").objectReferenceValue = roster;
            so.FindProperty("fontRegular").objectReferenceValue = font;
            so.FindProperty("openMainMenuFirst").boolValue = !autostartAct;
            so.FindProperty("verboseBootLog").boolValue = true;
            so.ApplyModifiedPropertiesWithoutUndo();

            EnsureBlackCamera(scene);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            AddToBuildSettings(ScenePath);

            LogMissing(overlay, map, roster, font, settings);
            Selection.activeObject = root;
            return root;
        }

        static Scene OpenOrCreateScene()
        {
            if (!System.IO.File.Exists(VNImportSettings.ToAbsolute(ScenePath)))
            {
                // A dirty current scene (the SampleScene test cube) must not raise a modal dialog here.
                EditorSceneManager.SaveOpenScenes();
                VNImportSettings.EnsureFolder("Assets/Rezonance/Scenes");
                return EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            }
            return EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        static void EnsureBlackCamera(Scene scene)
        {
            // Unity 6000.6 deprecated the FindObjectsSortMode overload; the parameterless one is the current form.
            var cameras = Object.FindObjectsByType<Camera>();
            foreach (var cam in cameras)
            {
                if (cam.gameObject.scene != scene) continue;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = Color.black;
                return;
            }

            var go = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
            SceneManager.MoveGameObjectToScene(go, scene);
            go.tag = "MainCamera";
            var c = go.GetComponent<Camera>();
            c.clearFlags = CameraClearFlags.SolidColor;
            c.backgroundColor = Color.black;
            c.orthographic = true;
        }

        static void AddToBuildSettings(string path)
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            for (var i = 0; i < scenes.Count; i++)
            {
                if (scenes[i].path == path)
                {
                    scenes[i].enabled = true;
                    EditorBuildSettings.scenes = scenes.ToArray();
                    return;
                }
            }
            scenes.Insert(0, new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        static void LogMissing(VNStageOverlay overlay, VNSpeakerMap map, VNCharacterRoster roster, TMP_FontAsset font, VNImportSettings settings)
        {
            if (overlay == null)
                VNLog.Warn(LogArea, "no VNStageOverlay at " + settings.StageOverlayPath + " - run Rezonance/Import Act I (READABLE) first");
            if (map == null)
                VNLog.Warn(LogArea, "no VNSpeakerMap at " + settings.SpeakerMapPath + " - run Rezonance/Import Act I (READABLE) first");
            if (roster == null)
                VNLog.Info(LogArea, "no VNCharacterRoster at " + settings.CharacterRosterPath +
                                     " - faces and notes follow the naming rules; run Rezonance/Build Character Roster to edit them in the Inspector");
            if (font == null)
                VNLog.Warn(LogArea, "no Cyrillic TMP font at " + VNFontGenerator.FontFolder +
                                    "/RezonanceArial.asset - run Rezonance/Tools/Generate TMP Font Assets");
            VNLog.Info(LogArea, "VN_Boot scene written to " + ScenePath);
        }
    }
}
