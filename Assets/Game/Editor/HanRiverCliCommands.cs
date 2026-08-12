using System.IO;
using Unity.Pipeline.Commands;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace HanRiverRPG.Editor
{
    /// <summary>Project-specific commands exposed through the official Unity CLI.</summary>
    public static class HanRiverCliCommands
    {
        private const string DemoScenePath = "Assets/Game/Scenes/KoreanTownDemo.unity";
        private const string SkillFolderPath = "Assets/Game/Data/Skills";

        [CliCommand("hanriver_status", "Return the Han River RPG project status")]
        public static string Status()
        {
            bool sceneExists = AssetDatabase.LoadAssetAtPath<SceneAsset>(DemoScenePath) != null;
            int skillCount = AssetDatabase.FindAssets(
                "t:SkillDefinition",
                new[] { SkillFolderPath }).Length;

            return $"Han River RPG ready | Unity {Application.unityVersion} | " +
                   $"scene={(sceneExists ? "ready" : "missing")} | skills={skillCount}";
        }

        [CliCommand("hanriver_validate_demo", "Validate the demo scene, data, controls, map blocks, and background")]
        public static string ValidateDemo()
        {
            DemoProjectValidator.ValidateFromCommandLine();
            return "Han River RPG demo validation passed.";
        }

        [CliCommand("hanriver_rebuild_demo", "Rebuild the editable demo scene and validate the result")]
        public static string RebuildDemo()
        {
            DemoProjectBuilder.BuildDemo();
            DemoProjectValidator.ValidateFromCommandLine();
            return "Han River RPG demo rebuilt and validated.";
        }

        [CliCommand("hanriver_capture_preview", "Capture the demo camera to Logs/DemoPreview.png")]
        public static string CapturePreview()
        {
            DemoPreviewCapture.CaptureFromCommandLine();
            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            return Path.Combine(projectRoot, "Logs", "DemoPreview.png");
        }

        [CliCommand("hanriver_open_map_editor", "Open the docked map placement editor tab")]
        public static string OpenMapEditor()
        {
            HanRiverMapEditorWindow.OpenWindow();
            return "Han River RPG docked map placement editor opened.";
        }

        [CliCommand("hanriver_validate_map_editor", "Prepare and validate the map placement HUD scene data")]
        public static string ValidateMapEditor()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (scene.path.Replace('\\', '/') != DemoScenePath)
            {
                if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                {
                    throw new System.OperationCanceledException(
                        "Map HUD validation was cancelled before changing scenes.");
                }

                scene = EditorSceneManager.OpenScene(DemoScenePath, OpenSceneMode.Single);
            }
            MapDefinition map = AssetDatabase.LoadAssetAtPath<MapDefinition>(
                "Assets/Game/Data/Maps/KoreanSpringTown.asset");
            GameObject backgroundObject = GameObject.Find("Pixel Korean Spring Town");
            SpriteRenderer renderer = backgroundObject != null
                ? backgroundObject.GetComponent<SpriteRenderer>()
                : null;

            if (map == null || renderer == null || renderer.sprite != map.PreviewImage)
            {
                throw new System.InvalidOperationException(
                    "The map HUD background is not synchronized with MapDefinition.PreviewImage.");
            }

            Transform userObjectsRoot = MapContentPersistence.EnsureUserObjectsRoot(false);
            if (userObjectsRoot == null || !MapContentPersistence.SaveUserObjectsPrefab())
            {
                throw new System.InvalidOperationException("The user object layout could not be prepared.");
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            string placementResult = HanRiverMapEditorWindow.RunPlacementSmokeTest();
            EditorSceneManager.SaveScene(scene);
            return $"Map placement HUD ready | user objects={userObjectsRoot.childCount} | {placementResult}";
        }
    }
}
