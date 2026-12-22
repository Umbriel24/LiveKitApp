using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace LiveKitHost {

    public enum HeadsetMode {
        //Passthrough: mondo reale + oggetti virtuali
        AR,
        //Solo scena virtuale, opaca
        VR
    }

    //Compone l'immagine pubblicata su LiveKit, in prima persona:
    // - AR: immagine della camera reale (ArBootstrap) + oggetti virtuali disegnati da una camera
    //       posizionata dove si trova la camera RGB del visore
    // - VR: scena virtuale vista dalla testa
    //L'uscita è sempre la stessa RenderTexture a risoluzione fissa: cambiare modalità non ripubblica la traccia.
    [DisallowMultipleComponent]
    public class StreamCompositor : MonoBehaviour {

        [Header("Modalità")]
        [SerializeField] private HeadsetMode initialMode = HeadsetMode.AR;
        [Tooltip("Se attivo, SetMode cambia anche ciò che vede chi indossa il visore: passthrough acceso/spento " +
                 "e sfondo della camera della testa. Da disattivare se l'app gestisce già la propria vista.")]
        [SerializeField] private bool controlHeadsetView = true;

        [Header("Sorgenti")]
        [Tooltip("Camera della testa. Vuoto = Camera.main.")]
        [SerializeField] private Camera headCamera;
        [Tooltip("Immagine della camera reale per la modalità AR. Vuoto = ArBootstrap sullo stesso GameObject.")]
        [SerializeField] private ArBootstrap cameraSource;

        [Header("Uscita")]
        [Tooltip("Risoluzione del video pubblicato. Conviene lo stesso rapporto d'aspetto della camera RGB.")]
        [SerializeField] private Vector2Int outputSize = new Vector2Int(1280, 960);
        [SerializeField, Range(5f, 60f)] private float frameRate = 30f;
        [Tooltip("Layer disegnati nello stream.")]
        [SerializeField] private LayerMask virtualLayers = ~0;

        [Header("AR: posa della camera RGB rispetto alla testa (da tarare)")]
        [Tooltip("Spostamento locale rispetto alla camera della testa, in metri.")]
        [SerializeField] private Vector3 arCameraPositionOffset = Vector3.zero;
        [Tooltip("Rotazione locale rispetto alla camera della testa, in gradi.")]
        [SerializeField] private Vector3 arCameraRotationOffset = Vector3.zero;
        [Tooltip("Campo visivo verticale usato finché non sono disponibili i parametri intrinseci della camera.")]
        [SerializeField] private float arFallbackVerticalFov = 60f;

        [Header("VR")]
        [SerializeField] private float vrVerticalFov = 90f;
        [Tooltip("Sfondo quando la scena non ha uno skybox.")]
        [SerializeField] private Color vrBackgroundColor = Color.black;

        //Texture da pubblicare: disponibile da Awake
        public RenderTexture OutputTexture { get; private set; }

        public HeadsetMode Mode { get; private set; }

        //Notifica il cambio di modalità (es. per un'app che gestisce da sé la vista del visore)
        public event Action<HeadsetMode> ModeChanged;

        private Camera _streamCamera;
        private RenderTexture _virtualLayer;
        private Material _alphaOver;
        private float _nextRenderTime;
        private bool _arIntrinsicsApplied;

        private void Awake() {
            if (cameraSource == null) cameraSource = GetComponent<ArBootstrap>();

            OutputTexture = CreateTexture("LiveKit Stream Output", 0);
            _virtualLayer = CreateTexture("LiveKit Stream Virtual Layer", 24);

            var shader = Resources.Load<Shader>("LiveKitHostAlphaOver");
            if (shader == null) {
                Debug.LogError("[StreamCompositor] Shader LiveKitHostAlphaOver non trovato in Resources");
            } else {
                _alphaOver = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            }

            Mode = initialMode;
        }

        private void Start() {
            if (headCamera == null) headCamera = Camera.main;
            if (headCamera == null) {
                Debug.LogError("[StreamCompositor] Nessuna camera: assegna headCamera o tagga la camera come MainCamera");
                enabled = false;
                return;
            }

            CreateStreamCamera();
            if (cameraSource != null) cameraSource.SetupCompleted += OnCameraSourceReady;
            SetMode(initialMode);
        }

        //ArBootstrap configura la camera dopo la richiesta del permesso: si riapplica la modalità corrente
        private void OnCameraSourceReady() {
            _arIntrinsicsApplied = false;
            if (controlHeadsetView) ApplyHeadsetView();
        }

        //Cambia modalità a runtime. La traccia LiveKit resta la stessa.
        public void SetMode(HeadsetMode mode) {
            Mode = mode;
            if (_streamCamera != null) ConfigureStreamCamera();
            if (controlHeadsetView) ApplyHeadsetView();
            Debug.Log($"[StreamCompositor] Modalità {mode}");
            ModeChanged?.Invoke(mode);
        }

        private RenderTexture CreateTexture(string textureName, int depth) {
            var texture = new RenderTexture(outputSize.x, outputSize.y, depth, RenderTextureFormat.ARGB32) {
                name = textureName
            };
            texture.Create();
            return texture;
        }

        //Camera dedicata allo stream: figlia della testa, disabilitata, disegnata a mano a frameRate
        private void CreateStreamCamera() {
            var cameraObject = new GameObject("LiveKit Stream Camera");
            cameraObject.transform.SetParent(headCamera.transform, false);

            _streamCamera = cameraObject.AddComponent<Camera>();
            _streamCamera.enabled = false;
            _streamCamera.stereoTargetEye = StereoTargetEyeMask.None;   //immagine mono, non per il visore
            _streamCamera.cullingMask = virtualLayers;
            _streamCamera.nearClipPlane = headCamera.nearClipPlane;
            _streamCamera.farClipPlane = headCamera.farClipPlane;
            _streamCamera.allowHDR = false;
            _streamCamera.allowMSAA = false;
            _streamCamera.aspect = (float)outputSize.x / outputSize.y;

            var cameraData = _streamCamera.GetUniversalAdditionalCameraData();
            cameraData.allowXRRendering = false;
            cameraData.renderPostProcessing = false;
        }

        private void ConfigureStreamCamera() {
            var streamTransform = _streamCamera.transform;
            if (Mode == HeadsetMode.AR) {
                //Sfondo trasparente: sotto c'è l'immagine della camera reale
                _streamCamera.clearFlags = CameraClearFlags.SolidColor;
                _streamCamera.backgroundColor = Color.clear;
                streamTransform.localPosition = arCameraPositionOffset;
                streamTransform.localRotation = Quaternion.Euler(arCameraRotationOffset);
                if (!_arIntrinsicsApplied) _streamCamera.fieldOfView = arFallbackVerticalFov;
            } else {
                ApplyVrBackground(_streamCamera);
                streamTransform.localPosition = Vector3.zero;
                streamTransform.localRotation = Quaternion.identity;
                _streamCamera.fieldOfView = vrVerticalFov;
            }
        }

        private void ApplyVrBackground(Camera target) {
            if (RenderSettings.skybox != null) {
                target.clearFlags = CameraClearFlags.Skybox;
            } else {
                target.clearFlags = CameraClearFlags.SolidColor;
                target.backgroundColor = new Color(vrBackgroundColor.r, vrBackgroundColor.g, vrBackgroundColor.b, 1f);
            }
        }

        //Vista di chi indossa il visore: in AR passthrough e sfondo trasparente, in VR scena opaca
        private void ApplyHeadsetView() {
            if (cameraSource != null) cameraSource.SetPassthroughActive(Mode == HeadsetMode.AR);
            if (headCamera == null) return;

            if (Mode == HeadsetMode.AR) {
                headCamera.clearFlags = CameraClearFlags.SolidColor;
                headCamera.backgroundColor = Color.clear;
            } else {
                ApplyVrBackground(headCamera);
            }
        }

        //Campo visivo della camera RGB dai parametri intrinseci, appena disponibili
        private void TryApplyArIntrinsics() {
            if (cameraSource == null || !cameraSource.TryGetCameraIntrinsics(out var verticalFov, out var aspect)) return;

            _arIntrinsicsApplied = true;
            _streamCamera.fieldOfView = verticalFov;

            var outputAspect = (float)outputSize.x / outputSize.y;
            Debug.Log($"[StreamCompositor] Camera RGB: FOV verticale {verticalFov:F1}°, aspect {aspect:F3}");
            if (Mathf.Abs(aspect - outputAspect) > 0.01f) {
                Debug.LogWarning($"[StreamCompositor] Aspect della camera ({aspect:F3}) diverso dall'uscita " +
                                 $"({outputAspect:F3}): imposta outputSize con lo stesso rapporto");
            }
        }

        private void LateUpdate() {
            if (_streamCamera == null || Time.unscaledTime < _nextRenderTime) return;
            _nextRenderTime = Time.unscaledTime + 1f / frameRate;

            if (Mode == HeadsetMode.AR && !_arIntrinsicsApplied) TryApplyArIntrinsics();

            RenderVirtualLayer();

            if (Mode == HeadsetMode.VR) {
                Graphics.Blit(_virtualLayer, OutputTexture);
                return;
            }

            //AR: camera reale come sfondo (nero finché non arriva il primo frame), oggetti virtuali sopra
            var background = cameraSource != null ? cameraSource.CameraTexture : null;
            Graphics.Blit(background != null ? background : Texture2D.blackTexture, OutputTexture);
            if (_alphaOver != null) Graphics.Blit(_virtualLayer, OutputTexture, _alphaOver);
        }

        private void RenderVirtualLayer() {
            var request = new RenderPipeline.StandardRequest { destination = _virtualLayer };
            if (RenderPipeline.SupportsRenderRequest(_streamCamera, request)) {
                RenderPipeline.SubmitRenderRequest(_streamCamera, request);
            } else {
                _streamCamera.targetTexture = _virtualLayer;
                _streamCamera.Render();
            }
            _streamCamera.targetTexture = null;
        }

        private void OnDestroy() {
            if (cameraSource != null) cameraSource.SetupCompleted -= OnCameraSourceReady;
            if (OutputTexture != null) OutputTexture.Release();
            if (_virtualLayer != null) _virtualLayer.Release();
            if (_alphaOver != null) Destroy(_alphaOver);
        }
    }
}
