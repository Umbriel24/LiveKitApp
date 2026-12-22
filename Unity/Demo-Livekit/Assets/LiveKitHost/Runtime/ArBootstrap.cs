using System;
using UnityEngine;
#if UNITY_ANDROID
using System.Collections;
using System.Runtime.InteropServices;
using UnityEngine.Android;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
#endif

namespace LiveKitHost {

    //Acquisisce l'immagine reale della camera del Quest in una texture, che LobbyHost pubblica su LiveKit.
    //Opzionalmente configura la camera per il passthrough (per progetti senza un proprio rig XR).
    //Agisce solo nel player Android: nell'editor non fa nulla.
    //Il codice AR è compilato anche nell'editor con target Android, così i pacchetti mancanti emergono subito.
    [DisallowMultipleComponent]
    public class ArBootstrap : MonoBehaviour {

        [Tooltip("Camera della testa. Vuoto = Camera.main.")]
        [SerializeField] private Camera targetCamera;

        [Tooltip("Configura la camera per il passthrough: sfondo trasparente, HDR e post-processing disattivati, " +
                 "TrackedPoseDriver sulla testa. Da disattivare se il progetto ha già un rig XR configurato.")]
        [SerializeField] private bool setupPassthroughCamera = true;

        [Tooltip("Copia ogni frame della camera reale in CameraTexture, pubblicata da LobbyHost.")]
        [SerializeField] private bool captureCameraImage = true;

        [Tooltip("Capovolge l'immagine in verticale prima di pubblicarla. Necessario su Quest 3: " +
                 "XRCpuImage.Transformation non ha effetto sull'orientamento del video ricevuto.")]
        [SerializeField] private bool flipVertically = true;

        //Ultima immagine della camera del visore: null finché non arriva il primo frame
        public Texture2D CameraTexture { get; private set; }

        //True quando la richiesta del permesso camera si è chiusa (concesso o no).
        //LobbyHost lo aspetta prima di chiedere il microfono: Android gestisce una richiesta alla volta.
        public bool CameraPermissionResolved { get; private set; }

        //Configurazione AR completata (sessione e ARCameraManager pronti). Chi gestisce la vista del visore
        //(StreamCompositor) la riapplica qui, perché la configurazione avviene dopo la richiesta del permesso.
        public event Action SetupCompleted;

        private static bool IsAndroidPlayer => Application.platform == RuntimePlatform.Android;

        private bool _passthroughActive = true;

        private void Awake() {
            if (!IsAndroidPlayer) CameraPermissionResolved = true;
        }

        //Passthrough acceso (AR) o spento (VR). Con il passthrough spento non arrivano immagini dalla camera.
        public void SetPassthroughActive(bool active) {
            _passthroughActive = active;
            ApplyPassthroughState();
        }

#if !UNITY_ANDROID
        private void ApplyPassthroughState() { }

        public bool TryGetCameraIntrinsics(out float verticalFov, out float aspect) {
            verticalFov = 0f;
            aspect = 0f;
            return false;
        }
#endif

#if UNITY_ANDROID
        private const string HeadsetCameraPermission = "horizonos.permission.HEADSET_CAMERA";
        private const float PermissionTimeoutSeconds = 30f;

        private ARCameraManager _cameraManager;
        private byte[] _rawPixels;      //immagine convertita, nell'ordine di righe del provider
        private GCHandle _pinnedRawPixels;
        private byte[] _pixels;         //dati caricati nella texture (eventualmente capovolti)

        private IEnumerator Start() {
            if (!IsAndroidPlayer) yield break;

            //Il permesso va concesso prima che il sottosistema camera parta: lo controlla solo all'avvio
            var hadPermission = Permission.HasUserAuthorizedPermission(HeadsetCameraPermission);
            yield return RequestCameraPermission();
            CameraPermissionResolved = true;

            var headCamera = targetCamera != null ? targetCamera : Camera.main;
            if (headCamera == null) {
                Debug.LogError("[ArBootstrap] Nessuna camera: assegna targetCamera o tagga la camera come MainCamera");
                yield break;
            }

            if (!setupPassthroughCamera && !captureCameraImage) yield break;

            EnsureArSession();
            if (setupPassthroughCamera) ConfigurePassthroughCamera(headCamera);

            var existingManager = headCamera.GetComponent<ARCameraManager>();
            _cameraManager = existingManager != null
                ? existingManager
                : headCamera.gameObject.AddComponent<ARCameraManager>();

            //ARCameraManager già presente nel rig e permesso appena concesso: il sottosistema è partito
            //senza permesso, quindi va riavviato per ricevere le immagini
            if (existingManager != null && !hadPermission) {
                _cameraManager.enabled = false;
            }
            ApplyPassthroughState();
            SetupCompleted?.Invoke();
        }

        private void ApplyPassthroughState() {
            if (_cameraManager != null) _cameraManager.enabled = _passthroughActive;
        }

        //Campo visivo verticale e rapporto d'aspetto della camera RGB, dai parametri intrinseci
        public bool TryGetCameraIntrinsics(out float verticalFov, out float aspect) {
            verticalFov = 0f;
            aspect = 0f;
            if (_cameraManager == null || !_cameraManager.enabled
                || !_cameraManager.TryGetIntrinsics(out var intrinsics)
                || intrinsics.focalLength.y <= 0f || intrinsics.resolution.y <= 0) {
                return false;
            }

            verticalFov = 2f * Mathf.Atan(intrinsics.resolution.y * 0.5f / intrinsics.focalLength.y) * Mathf.Rad2Deg;
            aspect = (float)intrinsics.resolution.x / intrinsics.resolution.y;
            return true;
        }

        private IEnumerator RequestCameraPermission() {
            if (Permission.HasUserAuthorizedPermission(HeadsetCameraPermission)) yield break;
            Permission.RequestUserPermission(HeadsetCameraPermission);

            var deadline = Time.realtimeSinceStartup + PermissionTimeoutSeconds;
            while (!Permission.HasUserAuthorizedPermission(HeadsetCameraPermission)
                   && Time.realtimeSinceStartup < deadline) {
                yield return null;
            }

            if (!Permission.HasUserAuthorizedPermission(HeadsetCameraPermission)) {
                Debug.LogError("[ArBootstrap] Permesso camera non concesso: niente immagine reale");
            }
        }

        //Crea la sessione AR solo se il progetto non ne ha già una
        private static void EnsureArSession() {
            if (FindAnyObjectByType<ARSession>() != null) return;
            new GameObject("AR Session").AddComponent<ARSession>();
        }

        private static void ConfigurePassthroughCamera(Camera headCamera) {
            //Sfondo trasparente: è il buco attraverso cui si vede il passthrough
            headCamera.clearFlags = CameraClearFlags.SolidColor;
            headCamera.backgroundColor = Color.clear;
            headCamera.allowHDR = false;
            headCamera.nearClipPlane = 0.05f;
            headCamera.GetUniversalAdditionalCameraData().renderPostProcessing = false;

            //La camera va disattivata mentre si aggiungono ARCameraManager e TrackedPoseDriver
            var cameraObject = headCamera.gameObject;
            cameraObject.SetActive(false);
            if (cameraObject.GetComponent<ARCameraManager>() == null) cameraObject.AddComponent<ARCameraManager>();
            if (cameraObject.GetComponent<TrackedPoseDriver>() == null) {
                var poseDriver = cameraObject.AddComponent<TrackedPoseDriver>();
                poseDriver.positionInput = new InputActionProperty(
                    new InputAction(binding: "<XRHMD>/centerEyePosition", expectedControlType: "Vector3"));
                poseDriver.rotationInput = new InputActionProperty(
                    new InputAction(binding: "<XRHMD>/centerEyeRotation", expectedControlType: "Quaternion"));
            }
            cameraObject.SetActive(true);

            Debug.Log("[ArBootstrap] Passthrough configurato");
        }

        private void Update() {
            if (!captureCameraImage || _cameraManager == null
                || !_cameraManager.TryAcquireLatestCpuImage(out var image)) return;

            int rowBytes;
            using (image) {
                //L'orientamento si corregge sotto con flipVertically:
                //sul Quest 3 Transformation.MirrorY e None producono lo stesso video capovolto
                var conversion = new XRCpuImage.ConversionParams(image, TextureFormat.RGBA32, XRCpuImage.Transformation.None);
                var size = image.GetConvertedDataSize(conversion);

                if (CameraTexture == null) {
                    CameraTexture = new Texture2D(image.width, image.height, TextureFormat.RGBA32, false, true);
                    _rawPixels = new byte[size];
                    _pinnedRawPixels = GCHandle.Alloc(_rawPixels, GCHandleType.Pinned);
                    _pixels = new byte[size];
                    Debug.Log($"[ArBootstrap] Camera attiva: {image.width}x{image.height}, flipVertically={flipVertically}");
                }

                if (size != _rawPixels.Length) return;
                image.Convert(conversion, _pinnedRawPixels.AddrOfPinnedObject(), size);
                rowBytes = size / image.height;
            }

            if (flipVertically) {
                var rows = _rawPixels.Length / rowBytes;
                for (var row = 0; row < rows; row++) {
                    Buffer.BlockCopy(_rawPixels, row * rowBytes, _pixels, (rows - 1 - row) * rowBytes, rowBytes);
                }
                CameraTexture.LoadRawTextureData(_pixels);
            } else {
                CameraTexture.LoadRawTextureData(_rawPixels);
            }
            CameraTexture.Apply(false);
        }

        private void OnDestroy() {
            if (_pinnedRawPixels.IsAllocated) _pinnedRawPixels.Free();
        }
#endif
    }
}
