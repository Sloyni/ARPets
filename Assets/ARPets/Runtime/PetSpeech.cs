using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace ARPets
{
    public sealed class PetSpeech : MonoBehaviour
    {
        private const string PermissionMessage = "Autorisez le micro pour donner un ordre vocal.";
        private const string Unavailable = "La reconnaissance vocale est indisponible. Utilisez « Lancer la balle ».";
        private readonly ConcurrentQueue<(int id, string phrase, string error)> responses = new();
        private int request;
        private float deadline;

        public event Action<string, string> Completed;
        public bool Listening { get; private set; }

        public void Listen()
        {
            if (Listening) return;
            int id = ++request;
            Listening = true;
            deadline = Time.unscaledTime + 20f;
#if UNITY_ANDROID && !UNITY_EDITOR
            if (UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Microphone))
                StartAndroid(id);
            else
            {
                var permission = new UnityEngine.Android.PermissionCallbacks();
                permission.PermissionGranted += _ => { if (Listening && id == request) StartAndroid(id); };
                permission.PermissionDenied += _ => responses.Enqueue((id, null, PermissionMessage));
                UnityEngine.Android.Permission.RequestUserPermission(UnityEngine.Android.Permission.Microphone, permission);
            }
#elif UNITY_IOS && !UNITY_EDITOR
            ARPetsListen(id, gameObject.name);
#else
            responses.Enqueue((id, null, Unavailable));
#endif
        }

        private void Update()
        {
            while (responses.TryDequeue(out var result))
            {
                if (!Listening || result.id != request) continue;
                Listening = false;
                StopNative();
                Completed?.Invoke(result.phrase, result.error);
            }
            if (!Listening || Time.unscaledTime < deadline) return;
            Listening = false;
            StopNative();
            Completed?.Invoke(null, "Aucun ordre entendu. Réessayez.");
        }

        private void OnDestroy() => StopNative();

        public static bool IsFetchCommand(string phrase)
        {
            if (string.IsNullOrWhiteSpace(phrase)) return false;
            var stripped = new StringBuilder();
            foreach (char character in phrase.ToLowerInvariant().Normalize(NormalizationForm.FormD))
                if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
                    stripped.Append(char.IsLetterOrDigit(character) ? character : ' ');
            string words = " " + Regex.Replace(stripped.ToString().Trim(), @"\s+", " ") + " ";
            return words.Contains(" ramene la balle ") || words.Contains(" rapporte la balle ") ||
                words.Contains(" va chercher la balle ") || words.Contains(" ramene moi la balle ");
        }

        private void StopNative()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (activity != null)
                activity.Call("runOnUiThread", new AndroidJavaRunnable(DestroyAndroid));
#elif UNITY_IOS && !UNITY_EDITOR
            ARPetsStopListening();
#endif
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        private AndroidJavaObject activity;
        private AndroidJavaObject recognizer;
        private SpeechListener listener;

        private void StartAndroid(int id)
        {
            if (activity == null)
            {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                activity = player.GetStatic<AndroidJavaObject>("currentActivity");
            }
            activity.Call("runOnUiThread", new AndroidJavaRunnable(() =>
            {
                try
                {
                    DestroyAndroid();
                    using var api = new AndroidJavaClass("android.speech.SpeechRecognizer");
                    if (!api.CallStatic<bool>("isRecognitionAvailable", activity))
                    {
                        responses.Enqueue((id, null, Unavailable));
                        return;
                    }
                    recognizer = api.CallStatic<AndroidJavaObject>("createSpeechRecognizer", activity);
                    listener = new SpeechListener(id, responses);
                    recognizer.Call("setRecognitionListener", listener);
                    using var intent = new AndroidJavaObject("android.content.Intent", "android.speech.action.RECOGNIZE_SPEECH");
                    Put(intent, "android.speech.extra.LANGUAGE_MODEL", "free_form");
                    Put(intent, "android.speech.extra.LANGUAGE", "fr-FR");
                    recognizer.Call("startListening", intent);
                }
                catch (Exception)
                {
                    responses.Enqueue((id, null, Unavailable));
                }
            }));
        }

        private static void Put(AndroidJavaObject intent, string key, string value)
        {
            using var ignored = intent.Call<AndroidJavaObject>("putExtra", key, value);
        }

        private void DestroyAndroid()
        {
            if (recognizer == null) return;
            recognizer.Call("destroy");
            recognizer.Dispose();
            recognizer = null;
            listener = null;
        }

        private sealed class SpeechListener : AndroidJavaProxy
        {
            private readonly int id;
            private readonly ConcurrentQueue<(int id, string phrase, string error)> queue;

            public SpeechListener(int id, ConcurrentQueue<(int id, string phrase, string error)> queue)
                : base("android.speech.RecognitionListener")
            {
                this.id = id;
                this.queue = queue;
            }

            [UnityEngine.Scripting.Preserve] public void onReadyForSpeech(AndroidJavaObject parameters) { }
            [UnityEngine.Scripting.Preserve] public void onBeginningOfSpeech() { }
            [UnityEngine.Scripting.Preserve] public void onRmsChanged(float rms) { }
            [UnityEngine.Scripting.Preserve] public void onBufferReceived(sbyte[] buffer) { }
            [UnityEngine.Scripting.Preserve] public void onEndOfSpeech() { }
            [UnityEngine.Scripting.Preserve] public void onPartialResults(AndroidJavaObject partial) { }
            [UnityEngine.Scripting.Preserve] public void onEvent(int type, AndroidJavaObject parameters) { }
            [UnityEngine.Scripting.Preserve] public void onError(int code) => queue.Enqueue((id, null, code switch
            {
                9 => PermissionMessage,
                6 or 7 => "Aucun ordre entendu. Réessayez.",
                1 or 2 => "Le service vocal ne répond pas. Vérifiez la connexion.",
                _ => Unavailable
            }));

            [UnityEngine.Scripting.Preserve] public void onResults(AndroidJavaObject bundle)
            {
                using var results = bundle.Call<AndroidJavaObject>("getStringArrayList", "results_recognition");
                int count = results?.Call<int>("size") ?? 0;
                string first = null;
                for (int i = 0; i < count; i++)
                {
                    using var candidate = results.Call<AndroidJavaObject>("get", i);
                    string phrase = candidate?.Call<string>("toString");
                    first ??= phrase;
                    if (!IsFetchCommand(phrase)) continue;
                    queue.Enqueue((id, phrase, null));
                    return;
                }
                queue.Enqueue((id, first, null));
            }
        }
#endif

#if UNITY_IOS && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")] private static extern void ARPetsListen(int id, string receiver);
        [System.Runtime.InteropServices.DllImport("__Internal")] private static extern void ARPetsStopListening();

        [UnityEngine.Scripting.Preserve] public void NativeSpeechResult(string value) => NativeCallback(value, false);
        [UnityEngine.Scripting.Preserve] public void NativeSpeechError(string value) => NativeCallback(value, true);

        private void NativeCallback(string value, bool error)
        {
            int pipe = value.IndexOf('|');
            if (pipe < 1 || !int.TryParse(value.Substring(0, pipe), out int id)) return;
            string payload = value.Substring(pipe + 1);
            responses.Enqueue(error ? (id, null, payload) : (id, payload, null));
        }
#endif
    }
}
