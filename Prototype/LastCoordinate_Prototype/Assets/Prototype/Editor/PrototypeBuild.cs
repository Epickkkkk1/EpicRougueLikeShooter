using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace LastCoordinate.Prototype.EditorTools
{
    public static class PrototypeBuild
    {
        const string ScenePath = "Assets/Prototype/Prototype.unity";

        [MenuItem("Last Coordinate/Prototype/Setup Scene")]
        public static void SetupScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var light = GameObject.Find("Directional Light");
            if (light != null) Object.DestroyImmediate(light);

            var cam = Camera.main;
            cam.orthographic = true;
            cam.orthographicSize = 9f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.06f, 0.06f, 0.09f);
            cam.transform.position = new Vector3(0f, 0f, -10f);

            new GameObject("GameManager").AddComponent<GameManager>();

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        }

        [MenuItem("Last Coordinate/Prototype/Build Windows")]
        public static void BuildWindows()
        {
            SetupScene();

            PlayerSettings.productName = "Last Coordinate (Prototype)";
            PlayerSettings.companyName = "LastCoordinate";
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 1280;
            PlayerSettings.defaultScreenHeight = 720;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = true;

            var outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Build"));
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = Path.Combine(outDir, "LastCoordinate_Prototype.exe"),
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            });

            Debug.Log($"PROTOTYPE BUILD: {report.summary.result}, {report.summary.totalErrors} errors, output {outDir}");
            if (report.summary.result != BuildResult.Succeeded) EditorApplication.Exit(1);
        }
    }
}
