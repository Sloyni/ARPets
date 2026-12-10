using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ARPets
{
    public sealed class WebPetRenderer : MonoBehaviour
    {
        public const int Width = 480;
        public const int Height = 640;
        private const string Bridge = "http://127.0.0.1:8767";
        private const float CameraHeight = 1.25f;
        private static readonly Plane Floor = new(Vector3.up, Vector3.zero);

        [SerializeField] private Camera view;
        [SerializeField] private GameObject simulationRoom;
        [SerializeField] private Transform ball;
        [SerializeField] private DogBreed[] breeds;
        [SerializeField] private Shader backdropShader;

        private readonly UniversalRenderPipeline.SingleCameraRequest renderRequest = new();
        private RenderTexture output;
        private Texture2D cameraFrame;
        private Texture2D capture;
        private GameObject backdrop;
        private Material backdropMaterial;
        private DogActor dog;
        private int breedIndex;
        private int coatIndex;
        private string owner;
        private int lastAction;
        private Vector3 cameraPosition = new(0, CameraHeight, -2.1f);
        private float yaw;
        private float pitch = 31f;

        [Serializable]
        private sealed class Frame
        {
            public int id;
            public string owner;
            public string action;
            public int actionId;
            public int breed;
            public int coat;
            public float x;
            public float y;
            public bool motion;
            public float yaw;
            public float pitch;
        }

        [Serializable]
        private sealed class BreedInfo
        {
            public string label;
            public string[] coats;
        }

        [Serializable]
        private sealed class Catalog
        {
            public BreedInfo[] breeds;
        }

        [Serializable]
        private sealed class FrameResult
        {
            public bool placed;
            public bool camera;
            public bool holding;
            public string state;
            public int actionId;
            public string notice;
        }

        public void Configure(Camera camera, GameObject room, Transform toy, DogBreed[] catalog, Shader shader)
        {
            view = camera;
            simulationRoom = room;
            ball = toy;
            breeds = catalog;
            backdropShader = shader;
        }

        private IEnumerator Start()
        {
            Application.runInBackground = true;
            Application.targetFrameRate = 30;
            QualitySettings.vSyncCount = 0;
            view.transform.SetPositionAndRotation(cameraPosition, Quaternion.Euler(pitch, yaw, 0));
            output = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
            output.Create();
            view.enabled = false;
            renderRequest.destination = output;
            view.aspect = (float)Width / Height;
            capture = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            cameraFrame = new Texture2D(2, 2, TextureFormat.RGB24, false) { wrapMode = TextureWrapMode.Clamp };

            backdrop = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(backdrop.GetComponent<Collider>());
            backdrop.name = "Vidéo de Safari";
            backdrop.transform.SetParent(view.transform, false);
            const float distance = 30f;
            float height = 2f * distance * Mathf.Tan(view.fieldOfView * .5f * Mathf.Deg2Rad);
            backdrop.transform.localPosition = Vector3.forward * distance;
            backdrop.transform.localScale = new Vector3(height * view.aspect, height, 1);
            backdropMaterial = new Material(backdropShader) { mainTexture = cameraFrame };
            var mesh = backdrop.GetComponent<MeshRenderer>();
            mesh.sharedMaterial = backdropMaterial;
            mesh.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mesh.receiveShadows = false;
            backdrop.SetActive(false);
            simulationRoom.SetActive(true);

            var catalog = new Catalog { breeds = Array.ConvertAll(breeds, breed => new BreedInfo { label = breed.label, coats = breed.coatNames }) };
            var body = System.Text.Encoding.UTF8.GetBytes(JsonUtility.ToJson(catalog));
            while (true)
            {
                using (var announce = UnityWebRequest.Put(Bridge + "/catalog", body))
                {
                    announce.timeout = 3;
                    yield return announce.SendWebRequest();
                    if (announce.result == UnityWebRequest.Result.Success) break;
                }
                yield return new WaitForSecondsRealtime(1);
            }
            Debug.Log("[ARPets Web] Rendu Unity connecté au serveur local.");

            while (true)
            {
                using var next = UnityWebRequest.Get(Bridge + "/next");
                next.timeout = 3;
                yield return next.SendWebRequest();
                if (next.result != UnityWebRequest.Result.Success)
                {
                    yield return new WaitForSecondsRealtime(.3f);
                    continue;
                }
                if (next.responseCode == 204) continue;

                var frame = JsonUtility.FromJson<Frame>(next.GetResponseHeader("x-frame-meta"));
                if (frame == null) continue;
                if (owner != frame.owner)
                {
                    ResetDog();
                    owner = frame.owner;
                    lastAction = 0;
                    yaw = 0;
                    pitch = 31f;
                }

                byte[] jpeg = next.downloadHandler.data;
                bool hasVideo = jpeg is { Length: > 0 } && cameraFrame.LoadImage(jpeg);
                simulationRoom.SetActive(!hasVideo);
                backdrop.SetActive(hasVideo);
                if (hasVideo && frame.motion)
                {
                    yaw = Mathf.LerpAngle(yaw, frame.yaw, .48f);
                    pitch = Mathf.Lerp(pitch, Mathf.Clamp(frame.pitch, 9f, 72f), .48f);
                }
                view.transform.SetPositionAndRotation(cameraPosition, Quaternion.Euler(pitch, yaw, 0));
                string notice = ApplyControls(frame);
                yield return null;
                RenderPipeline.SubmitRenderRequest(view, renderRequest);

                var previous = RenderTexture.active;
                RenderTexture.active = output;
                capture.ReadPixels(new Rect(0, 0, Width, Height), 0, 0, false);
                RenderTexture.active = previous;
                capture.Apply(false, false);
                byte[] rendered = capture.EncodeToJPG(79);
                var status = new FrameResult
                {
                    placed = dog != null, camera = hasVideo, holding = dog && dog.HoldingBall,
                    state = dog ? dog.State.ToString() : "Ready", actionId = lastAction, notice = notice
                };
                using var result = UnityWebRequest.Put(Bridge + "/result/" + frame.id, rendered);
                result.timeout = 3;
                result.SetRequestHeader("x-frame-meta", JsonUtility.ToJson(status));
                yield return result.SendWebRequest();
            }
        }

        private void Update()
        {
            if (dog) dog.Tick(Time.deltaTime, cameraPosition, true);
        }

        private void LateUpdate()
        {
            if (dog) dog.UpdateHeldBall();
        }

        private string ApplyControls(Frame frame)
        {
            int breed = Mathf.Clamp(frame.breed, 0, breeds.Length - 1);
            int coat = Mathf.Clamp(frame.coat, 0, breeds[breed].coats.Length - 1);
            if (dog && (breed != breedIndex || coat != coatIndex))
            {
                ball.gameObject.SetActive(false);
                dog.SetAppearance(breeds[breed], coat);
            }
            breedIndex = breed;
            coatIndex = coat;
            if (frame.actionId <= lastAction) return "";
            lastAction = frame.actionId;
            switch (frame.action)
            {
                case "place":
                    if (dog) return "";
                    var ray = view.ViewportPointToRay(new Vector3(frame.x, 1f - frame.y, 0));
                    if (!Floor.Raycast(ray, out float distance) || distance > 5f || distance < .65f) return "aim";
                    var position = ray.GetPoint(distance);
                    var go = new GameObject("Chien web");
                    var facing = cameraPosition - position;
                    facing.y = 0;
                    go.transform.SetPositionAndRotation(position, Quaternion.Euler(0, 27f, 0) * Quaternion.LookRotation(facing));
                    dog = go.AddComponent<DogActor>();
                    dog.SetAppearance(breeds[breed], coat);
                    return "";
                case "reset":
                    ResetDog();
                    return "";
                case "fetch":
                    if (!dog || dog.IsFetching) return "";
                    Vector3 right = view.transform.right;
                    Vector3 forward = view.transform.forward;
                    right.y = forward.y = 0;
                    ball.position = cameraPosition + view.transform.forward * .4f - Vector3.up * .2f;
                    var landing = dog.transform.position + right.normalized * .95f + forward.normalized * .9f;
                    landing.y = .055f;
                    dog.Fetch(ball, landing);
                    return "";
                case "rest":
                    if (dog)
                    {
                        MoveViewer(2.65f);
                        dog.ForceRest();
                    }
                    return "";
                case "approach":
                    if (dog) MoveViewer(1.38f);
                    return "";
                case "back":
                    if (dog) MoveViewer(2.6f);
                    return "";
                default:
                    return "";
            }
        }

        private void MoveViewer(float distance)
        {
            var away = cameraPosition - dog.transform.position;
            away.y = 0;
            if (away.sqrMagnitude < .01f) away = Vector3.back;
            cameraPosition = dog.transform.position + away.normalized * distance;
            cameraPosition.y = CameraHeight;
        }

        private void ResetDog()
        {
            if (dog)
            {
                dog.CancelFetch();
                Destroy(dog.gameObject);
            }
            dog = null;
            ball.gameObject.SetActive(false);
            cameraPosition = new Vector3(0, CameraHeight, -2.1f);
        }

        private void OnDestroy()
        {
            if (view) view.targetTexture = null;
            if (output) output.Release();
            Destroy(output);
            Destroy(capture);
            Destroy(cameraFrame);
            Destroy(backdropMaterial);
        }
    }
}
