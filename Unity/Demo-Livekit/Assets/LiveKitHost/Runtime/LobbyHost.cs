using System;
using System.Collections;
using LiveKit;
using LiveKit.Proto;
using UnityEngine;
using RoomOptions = LiveKit.RoomOptions;
#if UNITY_ANDROID
using UnityEngine.Android;
#endif

namespace LiveKitHost {

    //Host della lobby: crea la stanza tramite il backend, ci entra,
    //pubblica video (camera del visore o schermo) + microfono e riproduce l'audio dell'operatore dal browser.
    public class LobbyHost : MonoBehaviour {

        [Header("Backend")]
        [SerializeField] private string backendUrl = "http://localhost:5250";
        [Tooltip("Vuoto = usa l'URL restituito dal backend. Il visore lo imposta per collegarsi a LiveKit senza passare da Caddy.")]
        [SerializeField] private string livekitUrlOverride;

        [Header("Identità (vuoto = GUID generato all'avvio)")]
        [SerializeField] private string userId;
        [SerializeField] private string displayName;

        [SerializeField] private bool connectOnStart = true;

        [Header("Video")]
        [Tooltip("Immagine composta (AR o VR, con gli oggetti virtuali). Vuoto = StreamCompositor sullo stesso GameObject. " +
                 "Ha la precedenza su Camera Source.")]
        [SerializeField] private StreamCompositor streamCompositor;
        [Tooltip("Camera reale del visore senza oggetti virtuali, usata se non c'è uno StreamCompositor. " +
                 "Vuoto = ArBootstrap sullo stesso GameObject. Senza nessuna delle due viene pubblicato lo schermo di Unity.")]
        [SerializeField] private ArBootstrap cameraSource;

        private Room _room;
        private PlatformAudio _platformAudio;
        private PlatformAudioSource _micSource;
        private RtcVideoSource _videoSource;

        private void Awake() {
            if (string.IsNullOrWhiteSpace(userId)) userId = Guid.NewGuid().ToString();
            if (string.IsNullOrWhiteSpace(displayName)) displayName = Guid.NewGuid().ToString();
            if (cameraSource == null) cameraSource = GetComponent<ArBootstrap>();
            if (streamCompositor == null) streamCompositor = GetComponent<StreamCompositor>();
        }

        private bool HasActiveCameraSource => cameraSource != null && cameraSource.isActiveAndEnabled;

        private static bool IsAndroidPlayer => Application.platform == RuntimePlatform.Android;

        private void Start() {
            if (connectOnStart) StartCoroutine(StartHosting());
        }

        public IEnumerator StartHosting() {
            if (_room != null) yield break;

            //1. Creazione lobby dal backend
            CreateLobbyResponse lobby = null;
            string error = null;
            yield return LobbyApiClient.CreateLobby(backendUrl, userId, displayName,
                response => lobby = response,
                message => error = message);

            if (lobby == null) {
                Debug.LogError($"[LobbyHost] Creazione lobby fallita: {error}");
                yield break;
            }
            Debug.Log($"[LobbyHost] Lobby creata: {lobby.roomName} ({displayName})");

            //2. Connessione a LiveKit: url e token arrivano dal backend, la stanza è dentro il token
            _room = new Room();
            _room.TrackSubscribed += OnTrackSubscribed;
            _room.Disconnected += OnDisconnected;

            var livekitUrl = string.IsNullOrWhiteSpace(livekitUrlOverride) ? lobby.connection.url : livekitUrlOverride;
            var connect = _room.Connect(livekitUrl, lobby.connection.token, new RoomOptions());
            yield return connect;

            if (connect.IsError) {
                Debug.LogError($"[LobbyHost] Connessione a {livekitUrl} fallita");
                _room = null;
                yield break;
            }
            Debug.Log($"[LobbyHost] Connesso alla stanza {_room.Name}");

            //3. Microfono e 4. schermo
            yield return EnsureMicrophonePermission();
            yield return PublishMicrophone();
            yield return PublishScreen();
        }

        //Su Android il permesso va chiesto a runtime, prima di usare il microfono
        private IEnumerator EnsureMicrophonePermission() {
#if UNITY_ANDROID
            if (!IsAndroidPlayer) yield break;

            //Android gestisce una richiesta alla volta: prima si chiude quella della camera
            const float cameraPermissionWaitSeconds = 35f;
            var cameraDeadline = Time.realtimeSinceStartup + cameraPermissionWaitSeconds;
            while (HasActiveCameraSource && !cameraSource.CameraPermissionResolved
                   && Time.realtimeSinceStartup < cameraDeadline) {
                yield return null;
            }

            //Il riferimento a Microphone fa inserire a Unity RECORD_AUDIO nel manifest:
            //PlatformAudio è nativo e Unity potrebbe non rilevarlo da solo
            Debug.Log($"[LobbyHost] Microfoni disponibili: {Microphone.devices.Length}");

            if (Permission.HasUserAuthorizedPermission(Permission.Microphone)) yield break;
            Permission.RequestUserPermission(Permission.Microphone);

            const float timeoutSeconds = 30f;
            var deadline = Time.realtimeSinceStartup + timeoutSeconds;
            while (!Permission.HasUserAuthorizedPermission(Permission.Microphone)
                   && Time.realtimeSinceStartup < deadline) {
                yield return null;
            }

            if (!Permission.HasUserAuthorizedPermission(Permission.Microphone)) {
                Debug.LogWarning("[LobbyHost] Permesso microfono non concesso");
            }
#else
            yield break;
#endif
        }

        private IEnumerator PublishMicrophone() {
            //PlatformAudio usa l'audio nativo di WebRTC: cancellazione dell'eco
            //e riproduzione automatica delle tracce audio remote
            _platformAudio = new PlatformAudio();
            yield return _platformAudio.StartRecording();

            _micSource = new PlatformAudioSource(_platformAudio, new AudioProcessingOptions {
                EchoCancellation = true,
                NoiseSuppression = true,
                AutoGainControl = true
            });

            var track = LocalAudioTrack.CreateAudioTrack("host-mic", _micSource, _room);
            var publish = _room.LocalParticipant.PublishTrack(track, new TrackPublishOptions {
                Source = TrackSource.SourceMicrophone
            });
            yield return publish;

            if (publish.IsError) {
                Debug.LogError("[LobbyHost] Pubblicazione microfono fallita");
                yield break;
            }
            Debug.Log("[LobbyHost] Microfono pubblicato");
        }

        //Ordine di preferenza: immagine composta (StreamCompositor), camera reale (ArBootstrap), schermo di Unity
        private IEnumerator CreateVideoSource() {
            if (streamCompositor != null && streamCompositor.isActiveAndEnabled && streamCompositor.OutputTexture != null) {
                _videoSource = new TextureVideoSource(streamCompositor.OutputTexture);
                yield break;
            }

            if (IsAndroidPlayer && HasActiveCameraSource) {
                const float timeoutSeconds = 30f;
                var deadline = Time.realtimeSinceStartup + timeoutSeconds;
                while (cameraSource.CameraTexture == null && Time.realtimeSinceStartup < deadline) {
                    yield return null;
                }

                if (cameraSource.CameraTexture != null) {
                    _videoSource = new TextureVideoSource(cameraSource.CameraTexture);
                    yield break;
                }
                Debug.LogError("[LobbyHost] Nessuna immagine dalla camera: pubblico lo schermo");
            }

            _videoSource = new ScreenVideoSource();
        }

        private IEnumerator PublishScreen() {
            yield return CreateVideoSource();

            var track = LocalVideoTrack.CreateVideoTrack("host-screen", _videoSource, _room);
            //Il token host permette solo "microphone" e "screen_share": con SourceCamera verrebbe rifiutata
            var publish = _room.LocalParticipant.PublishTrack(track, new TrackPublishOptions {
                Source = TrackSource.SourceScreenshare,
                Simulcast = false,
                VideoEncoding = new VideoEncoding { MaxFramerate = 30, MaxBitrate = 3_000_000 }
            });
            yield return publish;

            if (publish.IsError) {
                Debug.LogError("[LobbyHost] Pubblicazione schermo fallita");
                yield break;
            }

            _videoSource.Start();
            StartCoroutine(_videoSource.Update());
            Debug.Log($"[LobbyHost] Video pubblicato ({_videoSource.GetWidth()}x{_videoSource.GetHeight()})");
        }

        private void OnTrackSubscribed(IRemoteTrack track, RemoteTrackPublication publication, RemoteParticipant participant) {
            //L'audio remoto lo riproduce PlatformAudio in automatico: qui basta loggare
            Debug.Log($"[LobbyHost] Ricevuta traccia {publication.Kind} da {participant.Name} ({participant.Identity})");
        }

        private void OnDisconnected(Room room) {
            Debug.Log("[LobbyHost] Disconnesso dalla stanza");
        }

        private void OnDestroy() {
            _videoSource?.Stop();
            _videoSource?.Dispose();
            _room?.Disconnect();
            _micSource?.Dispose();
            _platformAudio?.Dispose();
        }
    }
}
