using System;
using System.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ARPets.Editor
{
    [InitializeOnLoad]
    public static class DemoChecks
    {
        private const string Running = "ARPets.Checks.Running";
        private const string Breed = "ARPets.Breed";
        private const string Coat = "ARPets.Coat";
        private static IEnumerator checks;
        private static double deadline;

        static DemoChecks() => EditorApplication.playModeStateChanged += OnPlayState;

        [MenuItem("ARPets/Tester la simulation")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(DemoSetup.ScenePath);

            Require(PetSpeech.IsFetchCommand("Ramène la balle !"), "Reconnaissance de la phrase accentuée");
            Require(PetSpeech.IsFetchCommand("Va chercher la balle"), "Reconnaissance d'une variante");
            Require(!PetSpeech.IsFetchCommand("Je vois la balle"), "Filtrage d'une phrase hors commande");
            Require(!PetSpeech.IsFetchCommand(null), "Filtrage d'un résultat vide");
            SessionState.SetInt("ARPets.Checks.Breed", PlayerPrefs.GetInt(Breed, -1));
            SessionState.SetInt("ARPets.Checks.Coat", PlayerPrefs.GetInt(Coat, -1));
            PlayerPrefs.SetInt(Breed, 0);
            PlayerPrefs.SetInt(Coat, 0);
            SessionState.SetBool(Running, true);
            EditorApplication.isPlaying = true;
        }

        private static void OnPlayState(PlayModeStateChange change)
        {
            if (!SessionState.GetBool(Running, false)) return;
            if (change != PlayModeStateChange.EnteredPlayMode) return;
            checks = Verify().GetEnumerator();
            deadline = EditorApplication.timeSinceStartup + 75;
            EditorApplication.update += Tick;
        }

        private static void Tick()
        {
            try
            {
                if (!EditorApplication.isPlaying || EditorApplication.timeSinceStartup > deadline)
                    throw new InvalidOperationException("Délai du test en mode Play.");
                if (!checks.MoveNext()) Finish(true);
            }
            catch (Exception exception)
            {
                Debug.LogError($"[ARPets QA] ÉCHEC : {exception}");
                Finish(false);
            }
        }

        private static void Finish(bool success)
        {
            EditorApplication.update -= Tick;
            SessionState.SetBool(Running, false);
            Restore(Breed, "ARPets.Checks.Breed");
            Restore(Coat, "ARPets.Checks.Coat");
            PlayerPrefs.Save();
            if (success) Debug.Log("[ARPets QA] OK · placement, sommeil naturel, réveil, suivi, commande vocale simulée, port et retour de la balle, 17 apparences et repositionnement.");
            EditorApplication.isPlaying = false;
            if (Application.isBatchMode) EditorApplication.Exit(success ? 0 : 1);

            static void Restore(string preference, string key)
            {
                int value = SessionState.GetInt(key, -1);
                if (value < 0) PlayerPrefs.DeleteKey(preference);
                else PlayerPrefs.SetInt(preference, value);
            }
        }

        private static IEnumerable Verify()
        {
            yield return null;
            var demo = UnityEngine.Object.FindAnyObjectByType<PetDemo>();
            Require(demo && demo.IsSimulation, "Caméra de simulation active");
            demo.PlaceAtReticle();
            yield return null;
            Require(demo.Dog, "Chien placé au viseur");
            Require(demo.SelectedBreed.label == "Corgi", "Choix initial");
            var origin = demo.Dog.transform.position;
            Require(Mathf.Abs(origin.y) < .01f, "Placement au niveau du sol");

            demo.SimDistance(2.8f);
            foreach (var frame in Wait(() => demo.Dog.State == DogState.Sleep, 14, "sommeil après inactivité"))
                yield return frame;
            Require(Vector3.Distance(origin, demo.Dog.transform.position) < .05f, "Chien immobile pendant le repos");
            demo.SimDistance(1.45f);
            foreach (var frame in Wait(() => demo.Dog.State == DogState.Wake, 2, "réveil par proximité"))
                yield return frame;
            foreach (var frame in Wait(() => demo.Dog.State == DogState.Follow, 7, "suivi après le réveil"))
                yield return frame;
            foreach (var frame in Wait(() => demo.Dog.State == DogState.Idle, 5, "arrêt près de la caméra"))
                yield return frame;
            Require(Vector3.Distance(origin, demo.Dog.transform.position) > .4f, "Déplacement visible vers la caméra");

            demo.Listen();
            foreach (var frame in Wait(() => demo.Dog.State == DogState.ChaseBall, 2, "course vers la balle"))
                yield return frame;
            foreach (var frame in Wait(() => demo.Dog.HoldingBall, 6, "prise de la balle"))
                yield return frame;
            Require(demo.Dog.State == DogState.BringBall, "Retour avec la balle");
            foreach (var frame in Wait(() => !demo.Dog.IsFetching, 8, "dépôt de la balle"))
                yield return frame;
            Require(!demo.Dog.HoldingBall, "Balle relâchée");

            int coats = 0;
            for (int i = 0; i < 14; i++)
            {
                var catalog = demo.SelectedBreed;
                Require(catalog.controller.animationClips.Length == 6, $"Animations pour {catalog.label}");
                for (int j = 0; j < catalog.coats.Length; j++)
                {
                    yield return null;
                    var mesh = demo.Dog.GetComponentInChildren<SkinnedMeshRenderer>();
                    Require(mesh && mesh.sharedMesh && mesh.enabled, $"Maillage pour {catalog.label}");
                    Require(mesh.sharedMaterial && mesh.sharedMaterial.shader.name == "Universal Render Pipeline/Lit" &&
                        mesh.sharedMaterial.mainTexture, $"Texture URP pour {catalog.label}");
                    var animator = demo.Dog.GetComponentInChildren<Animator>();
                    int idle = Animator.StringToHash("Idle");
                    foreach (var frame in Wait(() => animator.GetCurrentAnimatorStateInfo(0).shortNameHash == idle &&
                        !animator.IsInTransition(0), 2, $"Lecture du clip pour {catalog.label}"))
                        yield return frame;
                    coats++;
                    demo.NextCoat();
                }
                demo.NextBreed(1);
            }
            Require(coats == 17 && demo.SelectedBreed.label == "Corgi", "Cycle des 14 races et 17 apparences");
            demo.ResetPlacement();
            yield return null;
            Require(!demo.Dog, "Réinitialisation");
            demo.PlaceAtReticle();
            Require(demo.Dog, "Nouveau placement");
        }

        private static IEnumerable Wait(Func<bool> condition, float seconds, string text)
        {
            float until = Time.unscaledTime + seconds;
            while (!condition() && Time.unscaledTime < until) yield return null;
            Require(condition(), text);
        }

        private static void Require(bool condition, string text)
        {
            if (!condition) throw new InvalidOperationException(text);
            Debug.Log($"[ARPets QA] OK · {text}");
        }
    }
}
