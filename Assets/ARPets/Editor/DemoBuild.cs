using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
#if UNITY_ANDROID
using System.Xml.Linq;
using UnityEditor.Android;
using UnityEditor.XR.ARCore;
#endif
#if UNITY_IOS
using UnityEditor.Callbacks;
using UnityEditor.iOS.Xcode;
#endif

namespace ARPets.Editor
{
    public static class DemoBuild
    {
        public static void Android() => Build(BuildTarget.Android, "Builds/Android/ARPets.apk");
        public static void iOS() => Build(BuildTarget.iOS, "Builds/iOS");
        public static void Windows() => Build(BuildTarget.StandaloneWindows64, "Builds/Windows/ARPets.exe");

        private static void Build(BuildTarget target, string path)
        {
            if (!BuildPipeline.IsBuildTargetSupported(BuildPipeline.GetBuildTargetGroup(target), target))
                throw new BuildFailedException($"Le module Unity {target} doit être installé.");
            if (target == BuildTarget.Android) EditorUserBuildSettings.buildAppBundle = false;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var report = BuildPipeline.BuildPlayer(new[] { DemoSetup.ScenePath }, path, target, BuildOptions.Development);
            if (report.summary.result != BuildResult.Succeeded)
                throw new BuildFailedException($"Build {target} : {report.summary.result}");
        }

#if UNITY_IOS
        [PostProcessBuild]
        public static void SetSpeechPermission(BuildTarget target, string path)
        {
            if (target != BuildTarget.iOS) return;
            string plistPath = Path.Combine(path, "Info.plist");
            var plist = new PlistDocument();
            plist.ReadFromFile(plistPath);
            plist.root.SetString("NSSpeechRecognitionUsageDescription", "La reconnaissance vocale permet de demander au chien de rapporter la balle.");
            plist.WriteToFile(plistPath);
            string projectPath = PBXProject.GetPBXProjectPath(path);
            var project = new PBXProject();
            project.ReadFromFile(projectPath);
            string framework = project.GetUnityFrameworkTargetGuid();
            project.AddFrameworkToProject(framework, "Speech.framework", false);
            project.AddFrameworkToProject(framework, "AVFoundation.framework", false);
            project.WriteToFile(projectPath);
        }
#endif
    }

#if UNITY_ANDROID
    public sealed class AndroidSpeechManifest : IPostGenerateGradleAndroidProject
    {
        public int callbackOrder => 10;

        public void OnPostGenerateGradleAndroidProject(string path)
        {
            string manifest = Path.Combine(path, "src", "main", "AndroidManifest.xml");
            XNamespace android = "http://schemas.android.com/apk/res/android";
            var xml = XDocument.Load(manifest);
            var root = xml.Root;
            string record = "android.permission.RECORD_AUDIO";
            if (!root.Elements("uses-permission").Any(e => (string)e.Attribute(android + "name") == record))
                root.AddFirst(new XElement("uses-permission", new XAttribute(android + "name", record)));
            var queries = root.Element("queries");
            if (queries == null)
            {
                queries = new XElement("queries");
                root.Add(queries);
            }
            // Incremental builds can reuse a manifest from when ARCore depth was required.
            const string depth = "com.google.ar.core.depth";
            if (ARCoreSettings.currentSettings?.depth == ARCoreSettings.Requirement.Optional)
                root.Elements("uses-feature").Where(e => (string)e.Attribute(android + "name") == depth).Remove();

            const string speech = "android.speech.RecognitionService";
            if (!queries.Elements("intent").Elements("action").Any(e => (string)e.Attribute(android + "name") == speech))
                queries.Add(new XElement("intent", new XElement("action", new XAttribute(android + "name", speech))));
            xml.Save(manifest);
        }
    }
#endif
}
