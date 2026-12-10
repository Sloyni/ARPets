using UnityEditor;
using UnityEngine;

namespace ARPets.Editor
{
    public static class DemoMcp
    {
        public static void PrepareLocalProject()
        {
            Configure();
            DemoSetup.Rebuild();
        }

        [MenuItem("ARPets/Configurer Unity MCP (local)")]
        public static void Configure()
        {
            EditorPrefs.SetBool("MCPForUnity.UseHttpTransport", true);
            EditorPrefs.SetString("MCPForUnity.HttpTransportScope", "local");
            EditorPrefs.SetString("MCPForUnity.HttpUrl", "http://127.0.0.1:8091");
            EditorPrefs.SetBool("MCPForUnity.AutoStartOnLoad", true);
            Debug.Log("[ARPets] Unity MCP configuré sur 127.0.0.1:8091. Le pont se connecte au prochain lancement de l’éditeur.");
        }
    }
}
