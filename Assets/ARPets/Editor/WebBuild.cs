using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ARPets.Editor
{
    public static class WebBuild
    {
        private const string ScenePath = "Assets/ARPets/Scenes/ARPetsWeb.unity";
        private const string PlayerPath = "Builds/Web-PC/ARPetsWeb.exe";

        [MenuItem("ARPets/Compiler le rendu web Windows")]
        public static void Windows()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.OpenScene(DemoSetup.ScenePath);
            var demo = Object.FindAnyObjectByType<PetDemo>();
            var serialized = new SerializedObject(demo);
            var catalog = serialized.FindProperty("breeds");
            var breeds = new DogBreed[catalog.arraySize];
            for (int i = 0; i < breeds.Length; i++)
                breeds[i] = (DogBreed)catalog.GetArrayElementAtIndex(i).boxedValue;
            var originalCamera = Read<Camera>("view");
            var room = Read<GameObject>("simulationRoom");
            var ball = Read<Transform>("ball");
            var session = Read<GameObject>("arSession");

            var host = new GameObject("Rendu web ARPets");
            var cameraObject = new GameObject("Caméra du rendu web");
            cameraObject.transform.SetParent(host.transform);
            var camera = cameraObject.AddComponent<Camera>();
            camera.backgroundColor = originalCamera.backgroundColor;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.nearClipPlane = originalCamera.nearClipPlane;
            camera.farClipPlane = originalCamera.farClipPlane;
            camera.fieldOfView = originalCamera.fieldOfView;
            camera.GetUniversalAdditionalCameraData().antialiasing = AntialiasingMode.FastApproximateAntialiasing;
            host.AddComponent<WebPetRenderer>().Configure(camera, room, ball, breeds,
                Shader.Find("Universal Render Pipeline/Unlit"));

            Object.DestroyImmediate(originalCamera.transform.root.gameObject);
            Object.DestroyImmediate(session);
            Object.DestroyImmediate(demo.gameObject);
            if (!EditorSceneManager.SaveScene(scene, ScenePath, true)) throw new BuildFailedException("Impossible d’enregistrer la scène web.");
            EditorSceneManager.OpenScene(DemoSetup.ScenePath);
            AssetDatabase.SaveAssets();

            Directory.CreateDirectory(Path.GetDirectoryName(PlayerPath));
            var report = BuildPipeline.BuildPlayer(new[] { ScenePath }, PlayerPath, BuildTarget.StandaloneWindows64, BuildOptions.None);
            if (report.summary.result != BuildResult.Succeeded)
                throw new BuildFailedException($"Rendu ARPets web : {report.summary.result}");

            T Read<T>(string property) where T : Object => (T)serialized.FindProperty(property).objectReferenceValue;
        }
    }
}
