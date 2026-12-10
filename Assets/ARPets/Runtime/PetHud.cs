using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;

namespace ARPets
{
    internal sealed class PetHud
    {
        private static readonly Color Ink = new(.053f, .098f, .094f);
        private static readonly Color Panel = new(.047f, .102f, .098f, .97f);
        private static readonly Color ButtonTone = new(.12f, .22f, .20f);
        private static readonly Color Mint = new(.72f, .99f, .72f);
        private static readonly Color Paper = new(.96f, .98f, .92f);
        private static readonly Color Muted = new(.72f, .81f, .77f);
        private static readonly Vector2 Bottom = new(.5f, 0);
        private static readonly Vector2 TopLeft = new(0, 1);
        private static readonly Vector2 TopRight = Vector2.one;
        private static readonly Vector2 Center = new(.5f, .5f);
        private readonly RectTransform safe;
        private readonly RectTransform picker;
        private readonly RectTransform controls;
        private readonly RectTransform diagnostics;
        private readonly RectTransform reticle;
        private readonly Image[] corners = new Image[8];
        private readonly Text breedText;
        private readonly Text coatText;
        private readonly Text pickerTitle;
        private readonly Text pickerStatus;
        private readonly Text petName;
        private readonly Text petStatus;
        private readonly Text mode;
        private readonly Text diagnosticText;
        private readonly Text voiceText;
        private readonly Text placeText;
        private readonly Button style;
        private readonly Button coat;
        private readonly Button place;
        private readonly Button voice;
        private readonly Button throwBall;
        private readonly Button placeAgain;
        private readonly Font font;
        private readonly Sprite rounded;
        private Rect lastSafeArea;
        private Vector2Int lastScreen;
        private float nextDiagnosticRefresh;

        public PetHud(PetDemo demo)
        {
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            rounded = MakeRoundedSprite();
            var root = new GameObject("Interface ARPets", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            root.transform.SetParent(demo.transform, false);
            root.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(420, 800);
            scaler.matchWidthOrHeight = .78f;
            safe = new GameObject("Zone sûre", typeof(RectTransform)).GetComponent<RectTransform>();
            safe.SetParent(root.transform, false);
            UpdateSafeArea();
            if (EventSystem.current == null)
            {
                var events = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
                events.transform.SetParent(root.transform, false);
            }

            var header = Box(safe, "Marque", TopLeft, TopLeft, new Vector2(20, -20), new Vector2(150, 71), Panel);
            Label(header, "ARPets", "ARPets", TopLeft, TopLeft, new Vector2(14, -7), new Vector2(120, 34), 28, Paper, true, TextAnchor.MiddleLeft);
            mode = Label(header, "Mode", "", TopLeft, TopLeft, new Vector2(15, -43), new Vector2(120, 16), 11, Mint, true, TextAnchor.MiddleLeft);
            style = Action(safe, "Style", "Style", TopRight, TopRight, new Vector2(-20, -22), new Vector2(78, 48), false, demo.ToggleSettings, out _);
            Action(safe, "Diagnostic", "⋯", TopRight, TopRight, new Vector2(-106, -22), new Vector2(44, 48), false, demo.ToggleDebug, out _);

            reticle = Area(safe, "Viseur", Center, Center, Vector2.zero, new Vector2(50, 50));
            for (int i = 0; i < 4; i++)
            {
                float x = i % 2 == 0 ? -19 : 19;
                float y = i < 2 ? -19 : 19;
                corners[2 * i] = Box(reticle, "Repère horizontal", Center, Center,
                    new Vector2(x - Mathf.Sign(x) * 4, y), new Vector2(10, 2), Mint, false).GetComponent<Image>();
                corners[2 * i + 1] = Box(reticle, "Repère vertical", Center, Center,
                    new Vector2(x, y - Mathf.Sign(y) * 4), new Vector2(2, 10), Mint, false).GetComponent<Image>();
            }

            picker = Box(safe, "Choix du chien", Bottom, Bottom, new Vector2(0, 24), new Vector2(364, 222), Panel);
            picker.GetComponent<Image>().raycastTarget = true;
            pickerTitle = Label(picker, "Titre", "", Bottom, Bottom, new Vector2(0, 190), new Vector2(320, 21), 13, Mint, true);
            breedText = Label(picker, "Race", "", Bottom, Bottom, new Vector2(0, 141), new Vector2(230, 42), 31, Paper, true);
            Action(picker, "Race précédente", "‹", Bottom, Bottom, new Vector2(-142, 139), new Vector2(46, 45), false, () => demo.NextBreed(-1), out _);
            Action(picker, "Race suivante", "›", Bottom, Bottom, new Vector2(142, 139), new Vector2(46, 45), false, () => demo.NextBreed(1), out _);
            coat = Action(picker, "Changer la robe", "", Bottom, Bottom, new Vector2(0, 105), new Vector2(180, 32), false, demo.NextCoat, out coatText);
            pickerStatus = Label(picker, "Aide de placement", "", Bottom, Bottom, new Vector2(0, 65), new Vector2(326, 36), 14, Muted, false);
            place = Action(picker, "Placer ou terminer", "", Bottom, Bottom, new Vector2(0, 14), new Vector2(330, 47), true, () =>
            {
                if (demo.Dog) demo.ToggleSettings();
                else demo.PlaceAtReticle();
            }, out placeText);

            controls = Box(safe, "Commandes du chien", Bottom, Bottom, new Vector2(0, 24), new Vector2(364, 148), Panel);
            controls.GetComponent<Image>().raycastTarget = true;
            petName = Label(controls, "Chien", "", Bottom, Bottom, new Vector2(0, 107), new Vector2(324, 28), 23, Paper, true);
            petStatus = Label(controls, "État du chien", "", Bottom, Bottom, new Vector2(0, 62), new Vector2(325, 39), 15, Muted, false);
            voice = Action(controls, "Commande vocale", "Parler", Bottom, Bottom, new Vector2(-85, 12), new Vector2(155, 44), true, demo.Listen, out voiceText);
            throwBall = Action(controls, "Lancer la balle", "Lancer la balle", Bottom, Bottom, new Vector2(85, 12), new Vector2(155, 44), false, demo.ThrowBall, out _);

            diagnostics = Box(safe, "Diagnostics", TopLeft, TopLeft, new Vector2(20, -104), new Vector2(294, 169), Panel);
            diagnostics.GetComponent<Image>().raycastTarget = true;
            diagnosticText = Label(diagnostics, "Télémétrie", "", TopLeft, TopLeft, new Vector2(14, -9), new Vector2(266, 61), 14, Paper, false, TextAnchor.UpperLeft);
            var rest = Action(diagnostics, "Tester le sommeil", "Dormir", TopLeft, TopLeft, new Vector2(12, -77), new Vector2(86, 34), false, demo.SimRest, out _);
            var approach = Action(diagnostics, "Tester l’approche", "Approcher", TopLeft, TopLeft, new Vector2(104, -77), new Vector2(86, 34), false, () => demo.SimDistance(1.45f), out _);
            var back = Action(diagnostics, "Tester l’éloignement", "Reculer", TopLeft, TopLeft, new Vector2(196, -77), new Vector2(86, 34), false, () => demo.SimDistance(2.8f), out _);
            placeAgain = Action(diagnostics, "Replacer", "Replacer le chien", TopLeft, TopLeft, new Vector2(12, -121), new Vector2(270, 35), false, demo.ResetPlacement, out _);
            rest.gameObject.SetActive(demo.IsSimulation);
            approach.gameObject.SetActive(demo.IsSimulation);
            back.gameObject.SetActive(demo.IsSimulation);
        }

        public void Refresh(string status, DogBreed breed, int coatIndex, DogActor dog, bool settings,
            bool debug, bool floor, bool listening, bool simulation, ARSessionState tracking, int planeCount, Vector3 camera)
        {
            UpdateSafeArea();
            bool hasDog = dog != null;
            picker.gameObject.SetActive(!hasDog || settings);
            controls.gameObject.SetActive(hasDog && !settings);
            reticle.gameObject.SetActive(!hasDog);
            style.gameObject.SetActive(hasDog);
            diagnostics.gameObject.SetActive(debug);
            mode.text = simulation ? "SIMULATION" : "RÉALITÉ AUGMENTÉE";
            if (picker.gameObject.activeSelf)
            {
                pickerTitle.text = hasDog ? "APPARENCE" : "CHOISISSEZ VOTRE CHIEN";
                breedText.text = breed.label;
                coat.interactable = breed.coats.Length > 1;
                coatText.text = breed.coats.Length > 1 ? $"{breed.coatNames[coatIndex]}   ›" : breed.coatNames[coatIndex];
                pickerStatus.text = hasDog ? "Choisissez une race ou une autre robe." : status;
                placeText.text = hasDog ? "Terminer" : "Placer le chien";
                place.interactable = hasDog || floor;
            }
            if (hasDog)
            {
                petName.text = breed.label;
                petStatus.text = status;
                voice.interactable = !listening && !dog.IsFetching && tracking == ARSessionState.SessionTracking;
                voiceText.text = listening ? "Écoute…" : simulation ? "Simuler la voix" : "Parler";
                throwBall.interactable = !dog.IsFetching && tracking == ARSessionState.SessionTracking;
            }
            foreach (var mark in corners) mark.color = floor ? Mint : Paper;
            if (debug && Time.unscaledTime >= nextDiagnosticRefresh)
            {
                nextDiagnosticRefresh = Time.unscaledTime + .15f;
                string distance = hasDog ? $"{Vector2.Distance(new Vector2(camera.x, camera.z), new Vector2(dog.transform.position.x, dog.transform.position.z)):0.00} m" : "—";
                diagnosticText.text = $"Suivi {tracking} · Plans {planeCount}\nChien {(hasDog ? dog.State.ToString() : "à placer")} · Distance {distance}\n{1f / Mathf.Max(.001f, Time.smoothDeltaTime):0} i/s · caméra {camera:F1}";
                placeAgain.interactable = hasDog;
            }
        }

        private void UpdateSafeArea()
        {
            Rect area = Screen.safeArea;
            var screen = new Vector2Int(Screen.width, Screen.height);
            if (screen == lastScreen && area == lastSafeArea) return;
            lastScreen = screen;
            lastSafeArea = area;
            safe.anchorMin = new Vector2(area.xMin / screen.x, area.yMin / screen.y);
            safe.anchorMax = new Vector2(area.xMax / screen.x, area.yMax / screen.y);
            safe.offsetMin = safe.offsetMax = Vector2.zero;
        }

        private Button Action(Transform parent, string name, string text, Vector2 anchor, Vector2 pivot,
            Vector2 position, Vector2 size, bool primary, UnityEngine.Events.UnityAction action, out Text title)
        {
            var control = Box(parent, name, anchor, pivot, position, size, primary ? Mint : ButtonTone);
            var image = control.GetComponent<Image>();
            image.raycastTarget = true;
            var button = control.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            var colors = button.colors;
            colors.highlightedColor = new Color(1f, 1f, .88f);
            colors.pressedColor = new Color(.8f, .83f, .76f);
            colors.disabledColor = new Color(.61f, .65f, .61f);
            button.colors = colors;
            button.onClick.AddListener(action);
            title = Label(control, text + " texte", text, Center, Center, Vector2.zero, size - new Vector2(10, 1), text.Length == 1 ? 24 : 16, primary ? Ink : Paper, true);
            return button;
        }

        private Text Label(Transform parent, string name, string value, Vector2 anchor, Vector2 pivot,
            Vector2 position, Vector2 size, int pixels, Color color, bool bold, TextAnchor alignment = TextAnchor.MiddleCenter)
        {
            var rect = Area(parent, name, anchor, pivot, position, size);
            var label = rect.gameObject.AddComponent<Text>();
            label.font = font;
            label.fontSize = pixels;
            label.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            label.alignment = alignment;
            label.color = color;
            label.text = value;
            label.raycastTarget = false;
            return label;
        }

        private RectTransform Box(Transform parent, string name, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size, Color tint, bool round = true)
        {
            var rect = Area(parent, name, anchor, pivot, position, size);
            var image = rect.gameObject.AddComponent<Image>();
            if (round)
            {
                image.sprite = rounded;
                image.type = Image.Type.Sliced;
            }
            image.color = tint;
            image.raycastTarget = false;
            return rect;
        }

        private static RectTransform Area(Transform parent, string name, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = pivot;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        private static Sprite MakeRoundedSprite()
        {
            const int size = 48;
            const int radius = 13;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.name = "Coins arrondis ARPets";
            texture.wrapMode = TextureWrapMode.Clamp;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = Mathf.Max(0, Mathf.Abs(x + .5f - size / 2f) - (size / 2f - radius));
                float dy = Mathf.Max(0, Mathf.Abs(y + .5f - size / 2f) - (size / 2f - radius));
                texture.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(radius + .5f - Mathf.Sqrt(dx * dx + dy * dy))));
            }
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0, 0, size, size), Center, 100, 0, SpriteMeshType.FullRect, new Vector4(15, 15, 15, 15));
        }
    }
}
