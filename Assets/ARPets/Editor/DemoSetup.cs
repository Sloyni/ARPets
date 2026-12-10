using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEditor.XR.ARCore;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using UnityEngine.XR.Management;

namespace ARPets.Editor
{
    public static class DemoSetup
    {
        public const string ScenePath = "Assets/ARPets/Scenes/ARPets.unity";
        private const string Output = "Assets/ARPets/Generated";
        private const string Source = "Assets/Realistic/Dogs";
        private static readonly (string folder, string name, float height, string[] coats)[] Dogs =
        {
            ("Corgi", "Corgi", .31f, new[] { "Fauve" }),
            ("G_Retriever", "Golden retriever", .57f, new[] { "Doré" }),
            ("Husky", "Husky", .56f, new[] { "Robe 1", "Robe 2" }),
            ("Labrador", "Labrador", .56f, new[] { "Robe 1", "Robe 2" }),
            ("Border_Collie", "Border collie", .50f, new[] { "Noir et blanc" }),
            ("Shepherd", "Berger allemand", .60f, new[] { "Noir et feu" }),
            ("Dalmatian", "Dalmatien", .57f, new[] { "Tacheté" }),
            ("Akita", "Akita", .62f, new[] { "Fauve" }),
            ("Pug", "Carlin", .30f, new[] { "Sable" }),
            ("Doberman", "Dobermann", .66f, new[] { "Noir et feu" }),
            ("Pitbull", "Pitbull", .48f, new[] { "Robe 1", "Robe 2" }),
            ("Bull_Terrier", "Bull-terrier", .49f, new[] { "Blanc" }),
            ("JR_Terrier", "Jack Russell", .29f, new[] { "Blanc et fauve" }),
            ("Toy_Terrier", "Toy-terrier", .24f, new[] { "Noir et feu" })
        };

        [MenuItem("ARPets/Ouvrir la démo")]
        public static void OpenDemo() => EditorSceneManager.OpenScene(ScenePath);

        [MenuItem("ARPets/Recréer les ressources de la démo")]
        public static void Rebuild()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Directory.CreateDirectory(Output);
            Directory.CreateDirectory("Assets/ARPets/Scenes");
            AssetDatabase.Refresh();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var breeds = Dogs.Select(CreateBreed).ToArray();

            var controller = new GameObject("ARPets");
            var demo = controller.AddComponent<PetDemo>();
            var session = new GameObject("Session AR");
            session.SetActive(false);
            session.AddComponent<ARSession>().attemptUpdate = true;
            session.AddComponent<ARInputManager>();
            var rig = new GameObject("Origine XR");
            var origin = rig.AddComponent<XROrigin>();
            var attachment = new GameObject("Caméra AR");
            attachment.tag = "MainCamera";
            attachment.transform.SetParent(rig.transform, false);
            var camera = attachment.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.11f, .20f, .19f);
            camera.nearClipPlane = .06f;
            camera.farClipPlane = 45;
            camera.fieldOfView = 61;
            attachment.AddComponent<AudioListener>();
            camera.GetUniversalAdditionalCameraData().antialiasing = AntialiasingMode.FastApproximateAntialiasing;
            origin.Camera = camera;
            origin.CameraFloorOffsetObject = attachment;
            origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.NotSpecified;
            origin.CameraYOffset = 0;

            var tracked = attachment.AddComponent<TrackedPoseDriver>();
            tracked.positionInput = new InputActionProperty(new InputAction("Position", InputActionType.Value, "<XRHMD>/centerEyePosition"));
            tracked.rotationInput = new InputActionProperty(new InputAction("Rotation", InputActionType.Value, "<XRHMD>/centerEyeRotation"));
            tracked.trackingStateInput = new InputActionProperty(new InputAction("Tracking", InputActionType.Value, "<XRHMD>/trackingState"));
            var arCamera = attachment.AddComponent<ARCameraManager>();
            arCamera.requestedFacingDirection = CameraFacingDirection.World;
            arCamera.requestedLightEstimation = LightEstimation.AmbientIntensity | LightEstimation.AmbientColor;
            var background = attachment.AddComponent<ARCameraBackground>();
            var depth = attachment.AddComponent<AROcclusionManager>();
            depth.requestedEnvironmentDepthMode = EnvironmentDepthMode.Fastest;
            var raycaster = rig.AddComponent<ARRaycastManager>();
            var planes = rig.AddComponent<ARPlaneManager>();
            planes.requestedDetectionMode = PlaneDetectionMode.Horizontal;
            var anchors = rig.AddComponent<ARAnchorManager>();
            foreach (Behaviour item in new Behaviour[] { tracked, arCamera, background, depth, raycaster, planes, anchors })
                item.enabled = false;

            var key = new GameObject("Lumière principale").AddComponent<Light>();
            key.type = LightType.Directional;
            key.color = new Color(1, .92f, .83f);
            key.intensity = 1.22f;
            key.shadows = LightShadows.Soft;
            key.transform.rotation = Quaternion.Euler(47, -42, 0);
            RenderSettings.sun = key;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.55f, .59f, .63f);
            var ball = Primitive("Balle", PrimitiveType.Sphere, null, Vector3.zero, Vector3.one * .11f,
                MakeMaterial("Balle mandarine", new Color(1f, .37f, .09f), .34f));
            ball.SetActive(false);
            var room = CreateRoom();
            room.SetActive(false);

            var serialized = new SerializedObject(demo);
            Set("view", camera);
            Set("arSession", session);
            Set("cameraManager", arCamera);
            Set("cameraBackground", background);
            Set("occlusion", depth);
            Set("trackedPose", tracked);
            Set("raycaster", raycaster);
            Set("planes", planes);
            Set("anchors", anchors);
            Set("simulationRoom", room);
            Set("ball", ball.transform);
            Set("keyLight", key);
            var catalog = serialized.FindProperty("breeds");
            catalog.arraySize = breeds.Length;
            for (int i = 0; i < breeds.Length; i++)
                catalog.GetArrayElementAtIndex(i).boxedValue = breeds[i];
            serialized.ApplyModifiedPropertiesWithoutUndo();
            ConfigureRendering();
            ConfigureMobile();
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
            Debug.Log($"[ARPets] Démo générée · {breeds.Length} races et {breeds.Sum(b => b.coats.Length)} apparences");

            void Set(string property, UnityEngine.Object value) => serialized.FindProperty(property).objectReferenceValue = value;
        }

        private static DogBreed CreateBreed((string folder, string name, float height, string[] coats) entry)
        {
            string root = $"{Source}/{entry.folder}";
            string animationFbx = Directory.GetFiles(root + "/FBX/Anim", "*_IP.fbx").Single().Replace('\\', '/');
            var clips = AssetDatabase.LoadAllAssetsAtPath(animationFbx).OfType<AnimationClip>()
                .Where(c => c.name.Contains('|')).GroupBy(c => c.name[(c.name.LastIndexOf('|') + 1)..], StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
            string controllerPath = $"{Output}/{entry.folder}.controller";
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
            if (!controller)
                controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);

            var graph = controller.layers[0].stateMachine;
            foreach (var state in graph.states) graph.RemoveState(state.state);
            var motions = new[]
            {
                ("Idle", "Idle_1", true),
                ("LieDown", "Lie_start", false),
                ("Sleep", "Lie_Sleep_loop", true),
                ("Wake", "Lie_end", false),
                ("Walk", "Walk_F_IP", true),
                ("Run", "Run_F_IP", true)
            };
            foreach (var (name, take, loop) in motions)
            {
                var imported = clips[take];
                string clipPath = $"{Output}/{entry.folder}_{name}.anim";
                var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPath);
                if (!clip)
                {
                    clip = UnityEngine.Object.Instantiate(imported);
                    AssetDatabase.CreateAsset(clip, clipPath);
                }
                else EditorUtility.CopySerialized(imported, clip);
                clip.name = name;
                var settings = AnimationUtility.GetAnimationClipSettings(clip);
                settings.loopTime = loop;
                AnimationUtility.SetAnimationClipSettings(clip, settings);
                var state = graph.AddState(name);
                state.motion = clip;
                if (name == "Idle") graph.defaultState = state;
            }

            var models = Directory.GetFiles(root + "/Prefabs", "*_IP*.prefab")
                .OrderBy(path => path, StringComparer.Ordinal).ToArray();
            if (models.Length != entry.coats.Length) throw new InvalidOperationException($"Robes du pack : {entry.folder}");
            string boneName = null;
            Vector3 mouthOffset = Vector3.zero;
            var prefabs = new GameObject[models.Length];
            for (int i = 0; i < models.Length; i++)
                prefabs[i] = CreateModel(models[i].Replace('\\', '/'), entry.folder, i, entry.height, controller, out boneName, out mouthOffset);

            EditorUtility.SetDirty(controller);
            return new DogBreed
            {
                label = entry.name, coats = prefabs, coatNames = entry.coats, controller = controller,
                shoulderHeight = entry.height, mouthBone = boneName, mouthOffset = mouthOffset,
                lieSeconds = clips["Lie_start"].length, wakeSeconds = clips["Lie_end"].length
            };
        }

        private static GameObject CreateModel(string source, string breed, int coat, float height,
            RuntimeAnimatorController controller, out string boneName, out Vector3 mouthOffset)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(source);
            if (!asset) throw new InvalidOperationException($"Modèle introuvable : {source}");
            var wrapper = new GameObject($"{breed} {coat + 1}");
            var model = (GameObject)PrefabUtility.InstantiatePrefab(asset, wrapper.transform);
            PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            model.transform.localPosition = Vector3.zero;
            var anim = model.GetComponentInChildren<Animator>(true);
            if (!anim) throw new InvalidOperationException($"Animator absent : {source}");
            anim.runtimeAnimatorController = controller;
            anim.applyRootMotion = false;
            foreach (var t in model.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.RemoveMonoBehavioursWithMissingScript(t.gameObject);
            foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
                renderer.sharedMaterials = renderer.sharedMaterials.Select(ConvertMaterial).ToArray();

            var bones = anim.GetComponentsInChildren<Transform>(true);
            var head = bones.FirstOrDefault(t => string.Equals(t.name, "head", StringComparison.OrdinalIgnoreCase));
            var tail = bones.FirstOrDefault(t => t.name.StartsWith("tail", StringComparison.OrdinalIgnoreCase));
            if (head && tail)
            {
                Vector3 facing = head.position - tail.position;
                facing.y = 0f;
                if (facing.sqrMagnitude > .000001f)
                    model.transform.rotation = Quaternion.Inverse(Quaternion.LookRotation(facing)) * model.transform.rotation;
            }
            var bounds = MeshBounds(model);
            float actual = Mathf.Max(.01f, bounds.size.y);
            float ratio = height * 1.28f / actual;
            model.transform.localScale *= ratio;
            model.transform.localPosition = Vector3.down * bounds.min.y * ratio;

            var mouth = bones.FirstOrDefault(t => t.name.Contains("jaw", StringComparison.OrdinalIgnoreCase)) ?? head;
            boneName = mouth ? mouth.name : "";
            mouthOffset = mouth ? mouth.InverseTransformVector(new Vector3(0, -.035f, height * .29f)) : Vector3.zero;
            string output = $"{Output}/{breed}_{coat + 1}.prefab";
            var saved = PrefabUtility.SaveAsPrefabAsset(wrapper, output);
            UnityEngine.Object.DestroyImmediate(wrapper);
            return saved;
        }

        private static Bounds MeshBounds(GameObject model)
        {
            var bounds = new Bounds();
            bool first = true;
            var mesh = new Mesh();
            foreach (var renderer in model.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                renderer.BakeMesh(mesh);
                foreach (Vector3 vertex in mesh.vertices)
                {
                    Vector3 world = renderer.transform.TransformPoint(vertex);
                    if (first) { bounds = new Bounds(world, Vector3.zero); first = false; }
                    else bounds.Encapsulate(world);
                }
            }
            UnityEngine.Object.DestroyImmediate(mesh);
            if (first) throw new InvalidOperationException($"Aucun maillage skinné : {model.name}");
            return bounds;
        }

        private static Material ConvertMaterial(Material input)
        {
            if (!input) return MakeMaterial("Chien défaut", Color.white);
            if (input.shader.name.StartsWith("Universal Render Pipeline/", StringComparison.Ordinal)) return input;
            string guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(input));
            string path = $"{Output}/{input.name}_{guid.Substring(0, 8)}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetColor("_BaseColor", input.HasProperty("_Color") ? input.GetColor("_Color") : Color.white);
            mat.SetTexture("_BaseMap", input.HasProperty("_MainTex") ? input.GetTexture("_MainTex") : input.mainTexture);
            mat.SetFloat("_Smoothness", .21f);
            mat.SetFloat("_Metallic", 0f);
            CopyMap("_BumpMap", "_NORMALMAP");
            CopyMap("_OcclusionMap", null);
            EditorUtility.SetDirty(mat);
            return mat;

            void CopyMap(string property, string keyword)
            {
                if (!input.HasProperty(property)) return;
                Texture texture = input.GetTexture(property);
                mat.SetTexture(property, texture);
                if (texture && keyword != null) mat.EnableKeyword(keyword);
            }
        }

        private static Material MakeMaterial(string name, Color color, float gloss = .12f)
        {
            string path = $"{Output}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness", gloss);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static GameObject Primitive(string name, PrimitiveType type, Transform parent, Vector3 center, Vector3 scale, Material mat)
        {
            var obj = GameObject.CreatePrimitive(type);
            obj.name = name;
            obj.transform.SetParent(parent, false);
            obj.transform.localPosition = center;
            obj.transform.localScale = scale;
            obj.GetComponent<Renderer>().sharedMaterial = mat;
            UnityEngine.Object.DestroyImmediate(obj.GetComponent<Collider>());
            return obj;
        }

        private static GameObject CreateRoom()
        {
            var room = new GameObject("Pièce simulée");
            var dark = MakeMaterial("Sim parquet sombre", new Color(.34f, .40f, .36f));
            var light = MakeMaterial("Sim parquet clair", new Color(.40f, .47f, .41f));
            var wall = MakeMaterial("Sim murs", new Color(.19f, .32f, .28f));
            var wood = MakeMaterial("Sim chêne", new Color(.44f, .24f, .12f));
            var pale = MakeMaterial("Sim céramique", new Color(.78f, .69f, .54f));
            var wool = MakeMaterial("Sim tapis", new Color(.71f, .54f, .35f));

            for (int i = -12; i < 12; i++)
                Primitive("Lame de parquet", PrimitiveType.Cube, room.transform,
                    new Vector3((i + .5f) * .5f, -.031f, 0), new Vector3(.496f, .06f, 12), (i & 1) == 0 ? dark : light);
            Primitive("Mur du fond", PrimitiveType.Cube, room.transform, new Vector3(0, 1.6f, 5.98f), new Vector3(12, 3.2f, .12f), wall);
            Primitive("Mur latéral", PrimitiveType.Cube, room.transform, new Vector3(-5.98f, 1.6f, 0), new Vector3(.12f, 3.2f, 12), wall);
            Primitive("Tapis", PrimitiveType.Cube, room.transform, new Vector3(.05f, .003f, .45f), new Vector3(2.5f, .009f, 2.75f), wool);
            Primitive("Console", PrimitiveType.Cube, room.transform, new Vector3(1.15f, .58f, 5.35f), new Vector3(2.4f, .15f, .63f), wood);
            foreach (float x in new[] { .12f, 2.18f })
                Primitive("Pieds console", PrimitiveType.Cube, room.transform, new Vector3(x, .28f, 5.35f), new Vector3(.10f, .55f, .5f), wood);
            Primitive("Vase", PrimitiveType.Cylinder, room.transform, new Vector3(1.92f, .8f, 5.33f), new Vector3(.26f, .15f, .26f), pale);
            return room;
        }

        private static void ConfigureRendering()
        {
            foreach (string path in new[] { "Assets/Settings/Mobile_Renderer.asset", "Assets/Settings/PC_Renderer.asset" })
            {
                var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(path);
                if (renderer.rendererFeatures.Any(feature => feature is ARBackgroundRendererFeature)) continue;
                var feature = ScriptableObject.CreateInstance<ARBackgroundRendererFeature>();
                feature.name = "Arrière-plan caméra AR";
                AssetDatabase.AddObjectToAsset(feature, renderer);
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out _, out long id);
                var serialized = new SerializedObject(renderer);
                var features = serialized.FindProperty("m_RendererFeatures");
                int index = features.arraySize++;
                features.GetArrayElementAtIndex(index).objectReferenceValue = feature;
                var map = serialized.FindProperty("m_RendererFeatureMap");
                map.arraySize = features.arraySize;
                map.GetArrayElementAtIndex(index).longValue = id;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(renderer);
            }
        }

        private static void ConfigureMobile()
        {
            if (!EditorBuildSettings.TryGetConfigObject<XRGeneralSettingsPerBuildTarget>(XRGeneralSettings.k_SettingsKey, out var settings))
            {
                settings = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                AssetDatabase.CreateAsset(settings, $"{Output}/Fournisseurs XR.asset");
                EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, settings, true);
            }
            ConfigureLoader(BuildTargetGroup.Android, "UnityEngine.XR.ARCore.ARCoreLoader");
            ConfigureLoader(BuildTargetGroup.iOS, "UnityEngine.XR.ARKit.ARKitLoader");
            if (ARCoreSettings.currentSettings)
                ARCoreSettings.currentSettings.depth = ARCoreSettings.Requirement.Optional;
            PlayerSettings.productName = "ARPets";
            PlayerSettings.companyName = "ARPets";
            PlayerSettings.bundleVersion = "0.1.0";
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.arpets.demo");
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.iOS, "com.arpets.demo");
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.OpenGLES3 });
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.iOS, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.iOS, new[] { GraphicsDeviceType.Metal });
            PlayerSettings.iOS.targetOSVersionString = "16.0";
            PlayerSettings.iOS.cameraUsageDescription = "La caméra permet de placer le chien dans votre pièce.";
            PlayerSettings.iOS.microphoneUsageDescription = "Le micro permet de demander au chien de rapporter la balle.";
            EditorUtility.SetDirty(settings);

            void ConfigureLoader(BuildTargetGroup target, string loader)
            {
                if (!settings.HasSettingsForBuildTarget(target)) settings.CreateDefaultSettingsForBuildTarget(target);
                if (!settings.HasManagerSettingsForBuildTarget(target)) settings.CreateDefaultManagerSettingsForBuildTarget(target);
                var general = settings.SettingsForBuildTarget(target);
                general.InitManagerOnStart = true;
                var manager = general.AssignedSettings;
                if (!manager.activeLoaders.Any(item => item.GetType().FullName == loader) &&
                    !XRPackageMetadataStore.AssignLoader(manager, loader, target))
                    throw new InvalidOperationException($"Impossible d'activer {loader} pour {target}");
                EditorUtility.SetDirty(general);
                EditorUtility.SetDirty(manager);
            }
        }
    }
}
