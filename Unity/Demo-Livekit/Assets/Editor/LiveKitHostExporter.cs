using System.IO;
using LiveKitHost;
using UnityEditor;
using UnityEngine;

//Esporta Assets/LiveKitHost come .unitypackage da consegnare a chi integra il visore in un altro progetto.
//Questo script resta fuori dal pacchetto.
//Da riga di comando (con il progetto chiuso nell'editor):
//  Unity.exe -batchmode -quit -projectPath <progetto> -executeMethod LiveKitHostExporter.Export
public static class LiveKitHostExporter {

    private const string PackageRoot = "Assets/LiveKitHost";
    private const string PrefabFolder = PackageRoot + "/Prefabs";
    private const string PrefabPath = PrefabFolder + "/LiveKitHost.prefab";
    private const string OutputPath = "Exports/LiveKitHost.unitypackage";

    //Valori iniziali del prefab: la VM condivisa del backend
    private const string DefaultBackendUrl = "http://192.168.1.100:5250";
    private const string DefaultLivekitUrl = "ws://192.168.1.100:7880";

    [MenuItem("Tools/LiveKit Host/Esporta pacchetto")]
    public static void Export() {
        EnsurePrefab();

        Directory.CreateDirectory(Path.GetDirectoryName(OutputPath));
        AssetDatabase.ExportPackage(PackageRoot, OutputPath, ExportPackageOptions.Recurse);

        var fullPath = Path.GetFullPath(OutputPath);
        Debug.Log($"[LiveKitHostExporter] Pacchetto esportato: {fullPath}");
        if (!Application.isBatchMode) EditorUtility.RevealInFinder(fullPath);
    }

    //Crea il prefab se manca e aggiunge i componenti introdotti dopo la sua creazione.
    //I valori già presenti nel prefab non vengono sovrascritti.
    private static void EnsurePrefab() {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) == null) CreatePrefab();

        var root = PrefabUtility.LoadPrefabContents(PrefabPath);
        try {
            var changed = false;

            var compositor = root.GetComponent<StreamCompositor>();
            if (compositor == null) {
                compositor = root.AddComponent<StreamCompositor>();
                var compositorSettings = new SerializedObject(compositor);
                compositorSettings.FindProperty("cameraSource").objectReferenceValue = root.GetComponent<ArBootstrap>();
                compositorSettings.ApplyModifiedPropertiesWithoutUndo();
                changed = true;
            }

            var hostSettings = new SerializedObject(root.GetComponent<LobbyHost>());
            var hostCompositor = hostSettings.FindProperty("streamCompositor");
            if (hostCompositor.objectReferenceValue == null) {
                hostCompositor.objectReferenceValue = compositor;
                hostSettings.ApplyModifiedPropertiesWithoutUndo();
                changed = true;
            }

            if (changed) {
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                Debug.Log($"[LiveKitHostExporter] Prefab aggiornato: {PrefabPath}");
            }
        } finally {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static void CreatePrefab() {
        if (!AssetDatabase.IsValidFolder(PrefabFolder)) AssetDatabase.CreateFolder(PackageRoot, "Prefabs");

        var root = new GameObject("LiveKitHost");
        try {
            var cameraSource = root.AddComponent<ArBootstrap>();
            var host = root.AddComponent<LobbyHost>();

            //Nel progetto di destinazione il rig XR è già configurato: si acquisisce solo l'immagine
            var cameraSettings = new SerializedObject(cameraSource);
            cameraSettings.FindProperty("setupPassthroughCamera").boolValue = false;
            cameraSettings.ApplyModifiedPropertiesWithoutUndo();

            var hostSettings = new SerializedObject(host);
            hostSettings.FindProperty("backendUrl").stringValue = DefaultBackendUrl;
            hostSettings.FindProperty("livekitUrlOverride").stringValue = DefaultLivekitUrl;
            hostSettings.FindProperty("cameraSource").objectReferenceValue = cameraSource;
            hostSettings.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Debug.Log($"[LiveKitHostExporter] Prefab creato: {PrefabPath}");
        } finally {
            Object.DestroyImmediate(root);
        }
    }
}
