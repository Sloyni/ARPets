using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace ARPets
{
    [RequireComponent(typeof(PetSpeech))]
    public sealed class PetDemo : MonoBehaviour
    {
        [SerializeField] private Camera view;
        [SerializeField] private GameObject arSession;
        [SerializeField] private ARCameraManager cameraManager;
        [SerializeField] private ARCameraBackground cameraBackground;
        [SerializeField] private AROcclusionManager occlusion;
        [SerializeField] private ARRaycastManager raycaster;
        [SerializeField] private ARPlaneManager planes;
        [SerializeField] private ARAnchorManager anchors;
        [SerializeField] private Behaviour trackedPose;
        [SerializeField] private GameObject simulationRoom;
        [SerializeField] private Transform ball;
        [SerializeField] private Light keyLight;
        [SerializeField] private DogBreed[] breeds;

        private readonly List<ARRaycastHit> hits = new();
        private readonly List<RaycastResult> uiHits = new();
        private PetSpeech speech;
        private PetHud hud;
        private DogActor dog;
        private Transform placement;
        private int breedIndex;
        private int coatIndex;
        private bool settings;
        private bool placing;
        private bool debug;
        private bool arReady;
        private bool surface;
        private bool simulation;
        private string notice;
        private float noticeUntil;
        private float pitch = 32f;
        private float yaw;
        private Vector3 baseLightColor;
        private float baseLightIntensity;
        private ARSessionState lastSessionState = ARSessionState.None;

        public DogActor Dog => dog;
        public Camera View => view;
        public bool IsSimulation => simulation;
        public DogBreed SelectedBreed => breeds[breedIndex];
        public int SelectedCoat => coatIndex;

        private void Awake()
        {
            simulation = !Application.isMobilePlatform;
            arSession.SetActive(!simulation);
            cameraManager.enabled = !simulation;
            cameraBackground.enabled = !simulation;
            occlusion.enabled = !simulation;
            trackedPose.enabled = !simulation;
            raycaster.enabled = !simulation;
            planes.enabled = !simulation;
            anchors.enabled = !simulation;
            simulationRoom.SetActive(simulation);
            Application.targetFrameRate = 60;
            if (simulation)
            {
                Application.runInBackground = true;
                view.transform.SetPositionAndRotation(new Vector3(0, 1.25f, -2.05f), Quaternion.Euler(pitch, 0, 0));
            }
            Color color = keyLight.color;
            baseLightColor = new Vector3(color.r, color.g, color.b);
            baseLightIntensity = keyLight.intensity;

            breedIndex = Mathf.Clamp(PlayerPrefs.GetInt("ARPets.Breed", 0), 0, breeds.Length - 1);
            coatIndex = Mathf.Clamp(PlayerPrefs.GetInt("ARPets.Coat", 0), 0, SelectedBreed.coats.Length - 1);
            speech = GetComponent<PetSpeech>();
            speech.Completed += OnSpoken;
            cameraManager.frameReceived += OnCameraFrame;
            hud = new PetHud(this);
            Debug.Log($"[ARPets] Démarrage · {(simulation ? "simulation" : SystemInfo.operatingSystem)} · {breeds.Length} races");
        }

        private void OnDestroy()
        {
            if (speech) speech.Completed -= OnSpoken;
            if (cameraManager) cameraManager.frameReceived -= OnCameraFrame;
        }

        private void Update()
        {
            if (simulation) SimulateInput();
            ARSessionState state = simulation ? ARSessionState.SessionTracking : ARSession.state;
            if (lastSessionState != state)
            {
                Debug.Log($"[ARPets] Session : {state}");
                lastSessionState = state;
            }
            arReady = state == ARSessionState.SessionTracking;
            if (dog && arReady) dog.Tick(Time.deltaTime, view.transform.position, true);

            surface = arReady && !dog && TryFloor(new Vector2(.5f, .50f), out _);
            if (arReady && !dog && !placing && TryPointer(out Vector2 screen))
                Place(view.ScreenToViewportPoint(screen));

            var status = Time.unscaledTime < noticeUntil ? notice :
                speech.Listening ? "À l’écoute… Dites « Ramène la balle »." :
                dog && !arReady ? "Suivi perdu. Balayez à nouveau la pièce." :
                dog ? Describe(dog.State) :
                placing ? "Ancrage du chien…" :
                SurfaceStatus(state);
            hud.Refresh(status, SelectedBreed, coatIndex, dog, settings, debug, surface,
                speech.Listening, simulation, state, planes.trackables.count, view.transform.position);
        }

        private void LateUpdate()
        {
            if (dog) dog.UpdateHeldBall();
        }

        private string SurfaceStatus(ARSessionState state) => state switch
        {
            ARSessionState.Unsupported => "Cet appareil ne prend pas en charge la réalité augmentée.",
            ARSessionState.NeedsInstall or ARSessionState.Installing => "Installation des services de réalité augmentée…",
            _ when surface => "Sol détecté. Touchez le sol ou placez au viseur.",
            _ => "Orientez la caméra vers le sol et déplacez-la lentement."
        };

        private static string Describe(DogState state) => state switch
        {
            DogState.LieDown => "Il s’allonge.",
            DogState.Sleep => "Il dort. Approchez-vous doucement.",
            DogState.Wake => "Il se réveille.",
            DogState.Follow => "Il vient vers vous.",
            DogState.ChaseBall => "Il court chercher la balle.",
            DogState.BringBall => "Il vous rapporte la balle.",
            _ => "Il est attentif."
        };

        public void ToggleSettings() => settings = !settings;
        public void ToggleDebug() => debug = !debug;
        public void NextBreed(int direction)
        {
            if (placing) return;
            breedIndex = (breedIndex + direction + breeds.Length) % breeds.Length;
            coatIndex = 0;
            ApplySelection();
        }

        public void NextCoat()
        {
            if (placing || SelectedBreed.coats.Length < 2) return;
            coatIndex = (coatIndex + 1) % SelectedBreed.coats.Length;
            ApplySelection();
        }

        private void ApplySelection()
        {
            ball.gameObject.SetActive(false);
            if (dog) dog.SetAppearance(SelectedBreed, coatIndex);
            PlayerPrefs.SetInt("ARPets.Breed", breedIndex);
            PlayerPrefs.SetInt("ARPets.Coat", coatIndex);
            PlayerPrefs.Save();
            Debug.Log($"[ARPets] Sélection : {SelectedBreed.label} / {SelectedBreed.coatNames[coatIndex]}");
        }

        public void PlaceAtReticle() => Place(new Vector2(.5f, .50f));

        private async void Place(Vector2 viewport)
        {
            if (dog || placing || !TryFloor(viewport, out var floor)) return;
            placing = true;
            try
            {
                if (!simulation)
                {
                    var result = await anchors.TryAddAnchorAsync(floor);
                    if (this == null) return;
                    if (!result.status.IsSuccess() || !result.value)
                    {
                        Toast("L’ancrage a échoué. Visez une autre zone du sol.");
                        Debug.LogWarning($"[ARPets] Ancrage refusé : {result.status}");
                        return;
                    }
                    placement = result.value.transform;
                }
                else
                {
                    placement = new GameObject("Ancrage simulé").transform;
                    placement.position = floor.position;
                }
                Vector3 facing = view.transform.position - floor.position;
                facing.y = 0f;
                Quaternion rotation = facing.sqrMagnitude > .01f
                    ? Quaternion.LookRotation(Quaternion.Euler(0, 35, 0) * facing) : Quaternion.identity;
                var dogObject = new GameObject("Chien");
                dogObject.transform.SetParent(placement, false);
                dogObject.transform.SetPositionAndRotation(floor.position, rotation);
                dog = dogObject.AddComponent<DogActor>();
                dog.SetAppearance(SelectedBreed, coatIndex);
                settings = false;
                Debug.Log($"[ARPets] Placé à {floor.position:F2}");
            }
            finally { placing = false; }
        }

        public void ResetPlacement()
        {
            if (placing) return;
            if (dog) dog.CancelFetch();
            if (placement) Destroy(placement.gameObject);
            placement = null;
            dog = null;
            ball.gameObject.SetActive(false);
            settings = false;
            Debug.Log("[ARPets] Placement réinitialisé.");
        }

        public void Listen()
        {
            if (!dog || dog.IsFetching || !arReady) return;
            noticeUntil = 0f;
            if (simulation)
            {
                OnSpoken("Ramène la balle", null);
                return;
            }
            speech.Listen();
        }

        public void ThrowBall()
        {
            if (!dog || dog.IsFetching || !arReady) return;
            if (!FindLanding(out Vector3 landing))
            {
                Toast("Visez un peu plus loin sur le sol pour lancer la balle.");
                return;
            }
            ball.position = view.transform.position + view.transform.forward * .35f - Vector3.up * .25f;
            dog.Fetch(ball, landing + Vector3.up * .055f);
            Debug.Log($"[ARPets] Balle lancée vers {landing:F2}");
        }

        private void OnSpoken(string phrase, string error)
        {
            if (error != null) { Toast(error); return; }
            if (PetSpeech.IsFetchCommand(phrase)) ThrowBall();
            else Toast("Essayez « Ramène la balle ».");
        }

        private bool FindLanding(out Vector3 landing)
        {
            var samples = new[] { new Vector2(.70f, .52f), new Vector2(.30f, .52f), new Vector2(.5f, .59f),
                new Vector2(.68f, .44f), new Vector2(.32f, .44f), new Vector2(.5f, .46f) };
            foreach (var sample in samples)
            {
                if (!TryFloor(sample, out var floor) || Mathf.Abs(floor.position.y - dog.transform.position.y) > .22f) continue;
                float distance = Vector3.Distance(dog.transform.position, floor.position);
                if (distance < .65f || distance > 3.3f) continue;
                landing = floor.position;
                return true;
            }
            landing = default;
            return false;
        }

        private bool TryFloor(Vector2 viewport, out Pose pose)
        {
            if (simulation)
            {
                Ray ray = view.ViewportPointToRay(viewport);
                if (new Plane(Vector3.up, Vector3.zero).Raycast(ray, out float distance) && distance < 9f)
                {
                    var point = ray.GetPoint(distance);
                    if (Mathf.Abs(point.x) <= 6f && Mathf.Abs(point.z) <= 6f)
                    {
                        pose = new Pose(point, Quaternion.identity);
                        return true;
                    }
                }
            }
            else if (arReady && raycaster.Raycast(view.ViewportToScreenPoint(viewport), hits, TrackableType.PlaneWithinPolygon))
            {
                foreach (var hit in hits)
                {
                    ARPlane plane = planes.GetPlane(hit.trackableId);
                    if (!plane || plane.alignment != PlaneAlignment.HorizontalUp || hit.distance > 5f) continue;
                    if (plane.transform.position.y > view.transform.position.y - .65f) continue;
                    pose = new Pose(hit.pose.position, Quaternion.identity);
                    return true;
                }
            }
            pose = default;
            return false;
        }

        private bool TryPointer(out Vector2 screen)
        {
            screen = default;
            var touch = Touchscreen.current?.primaryTouch;
            if (touch != null && touch.press.wasPressedThisFrame) screen = touch.position.ReadValue();
            else if (simulation && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
                screen = Mouse.current.position.ReadValue();
            else return false;

            if (EventSystem.current == null) return true;
            uiHits.Clear();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = screen }, uiHits);
            return uiHits.Count == 0;
        }

        private void OnCameraFrame(ARCameraFrameEventArgs frame)
        {
            if (frame.lightEstimation.averageBrightness is float brightness)
                keyLight.intensity = Mathf.Lerp(keyLight.intensity, baseLightIntensity * Mathf.Clamp(brightness * 1.8f, .5f, 1.6f), .08f);
            if (frame.lightEstimation.colorCorrection is Color correction)
                keyLight.color = Color.Lerp(keyLight.color, new Color(baseLightColor.x, baseLightColor.y, baseLightColor.z) * correction, .08f);
        }

        private void Toast(string message)
        {
            notice = message;
            noticeUntil = Time.unscaledTime + 4f;
            Debug.Log($"[ARPets] {message}");
        }

        public void SimRest()
        {
            if (!simulation || !dog) return;
            SimDistance(2.8f);
            dog.ForceRest();
        }

        public void SimDistance(float distance)
        {
            if (!simulation || !dog) return;
            Vector3 away = view.transform.position - dog.transform.position;
            away.y = 0;
            if (away.sqrMagnitude < .01f) away = Vector3.back;
            Vector3 point = dog.transform.position + away.normalized * distance;
            point.y = view.transform.position.y;
            view.transform.position = point;
        }

        private void SimulateInput()
        {
            var keys = Keyboard.current;
            if (keys == null) return;
            if (keys.f1Key.wasPressedThisFrame) ToggleDebug();
            if (keys.spaceKey.wasPressedThisFrame && !dog) PlaceAtReticle();
            if (keys.bKey.wasPressedThisFrame) ThrowBall();
            if (keys.nKey.wasPressedThisFrame) SimRest();
            if (keys.rKey.wasPressedThisFrame) ResetPlacement();

            float dt = Time.unscaledDeltaTime;
            yaw += ((keys.rightArrowKey.isPressed ? 1f : 0f) - (keys.leftArrowKey.isPressed ? 1f : 0f)) * 95f * dt;
            pitch = Mathf.Clamp(pitch + ((keys.downArrowKey.isPressed ? 1f : 0f) - (keys.upArrowKey.isPressed ? 1f : 0f)) * 70f * dt, 5f, 78f);
            view.transform.rotation = Quaternion.Euler(pitch, yaw, 0);
            float x = ((keys.dKey.isPressed ? 1f : 0f) - (keys.aKey.isPressed || keys.qKey.isPressed ? 1f : 0f));
            float z = ((keys.wKey.isPressed || keys.zKey.isPressed ? 1f : 0f) - (keys.sKey.isPressed ? 1f : 0f));
            Vector3 movement = Quaternion.Euler(0, yaw, 0) * Vector3.ClampMagnitude(new Vector3(x, 0, z), 1f);
            view.transform.position += movement * (dt * 1.6f);
        }

        private void OnDrawGizmosSelected()
        {
            if (!dog) return;
            Gizmos.color = new Color(.2f, 1f, .68f);
            Gizmos.DrawWireSphere(dog.transform.position, DogActor.WakeRadius);
            Gizmos.color = new Color(.2f, .7f, 1f);
            Gizmos.DrawWireSphere(dog.transform.position, DogActor.FollowRadius);
        }
    }
}
