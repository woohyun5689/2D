using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace HanRiverRPG.Editor
{
    /// <summary>Renders the demo camera for quick visual QA without entering Play Mode.</summary>
    public static class DemoPreviewCapture
    {
        private const string ScenePath = "Assets/Game/Scenes/KoreanTownDemo.unity";
        private const string OutputPath = "Logs/DemoPreview.png";

        [MenuItem("Tools/Han River RPG/Capture Demo Preview")]
        public static void CaptureFromCommandLine()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null)
            {
                throw new InvalidOperationException("Build the demo scene before capturing a preview.");
            }

            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Camera camera = UnityEngine.Object.FindFirstObjectByType<Camera>();
            if (camera == null)
            {
                throw new InvalidOperationException("The demo scene has no Camera.");
            }

            const int width = 1280;
            const int height = 720;
            RenderTexture target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            Texture2D image = new Texture2D(width, height, TextureFormat.RGB24, false);
            RenderTexture previousActive = RenderTexture.active;
            RenderTexture previousTarget = camera.targetTexture;

            try
            {
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0f, 0f, width, height), 0, 0, false);
                image.Apply(false, false);

                string projectRoot = Directory.GetParent(Application.dataPath).FullName;
                string absoluteOutput = Path.Combine(projectRoot, OutputPath);
                Directory.CreateDirectory(Path.GetDirectoryName(absoluteOutput));
                File.WriteAllBytes(absoluteOutput, image.EncodeToPNG());
                Debug.Log("Han River RPG: demo preview saved to " + absoluteOutput);
            }
            finally
            {
                camera.targetTexture = previousTarget;
                RenderTexture.active = previousActive;
                target.Release();
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(image);
            }
        }
    }
}
