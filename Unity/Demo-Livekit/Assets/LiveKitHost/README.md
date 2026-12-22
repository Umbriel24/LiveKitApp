# LiveKit Host for Meta Quest

Unity components that turn a Meta Quest application into the host of a LiveKit lobby: the headset creates a room through the LiveKitApp backend, publishes a first-person video of what the wearer sees (real world and virtual content in AR, virtual scene in VR) together with the microphone, and plays back the audio of the browser operators.

## 1. Contents

| Path | Description |
|---|---|
| `Runtime/LobbyHost.cs` | Lobby lifecycle: room creation, connection, audio and video publication |
| `Runtime/LobbyApiClient.cs` | HTTP client for the backend (`POST /rooms`) and response DTOs |
| `Runtime/StreamCompositor.cs` | Composes the published video: camera image plus virtual layer (AR) or virtual scene (VR); runtime mode switch |
| `Runtime/ArBootstrap.cs` | Headset camera permission, camera image capture, passthrough on/off, optional passthrough camera setup |
| `Runtime/Resources/LiveKitHostAlphaOver.shader` | Blend shader used by `StreamCompositor` (loaded from Resources) |
| `Prefabs/LiveKitHost.prefab` | `LobbyHost`, `ArBootstrap` and `StreamCompositor`, pre-configured for the shared backend |

All types are in the `LiveKitHost` namespace.

## 2. Requirements

### 2.1 Editor and platform

| Item | Value |
|---|---|
| Unity | 6000.3 (tested with 6000.3.21f1), Universal Render Pipeline |
| Build target | Android, ARM64, IL2CPP |
| Minimum API level | 32 (Android 12L) |
| Device | Meta Quest 3 / 3S |

### 2.2 Package dependencies

The `.unitypackage` does not carry package dependencies. Add the following entries to `Packages/manifest.json`, or install them from the Package Manager:

```json
"io.livekit.livekit-sdk": "https://github.com/livekit/client-sdk-unity.git#356bf5dfe079fd981cd514271b32d6cfe5d5516f",
"com.unity.xr.openxr": "1.16.1",
"com.unity.xr.meta-openxr": "2.7.0",
"com.unity.inputsystem": "1.20.0"
```

`com.unity.xr.meta-openxr` brings in AR Foundation. The LiveKit SDK is pinned to the commit the components were tested with.

### 2.3 Project settings

| Setting | Location | Value |
|---|---|---|
| XR plug-in | Project Settings > XR Plug-in Management > Android | OpenXR |
| OpenXR features | Project Settings > XR Plug-in Management > OpenXR > Android | Meta Quest feature group enabled, including Camera (Passthrough) |
| Minimum API level | Player > Android > Other Settings | Android 12L (API 32) |
| Run in background | Player > Resolution and Presentation | Enabled |
| Active input handling | Player > Other Settings | Input System Package (or Both) |
| Internet access | Player > Android > Other Settings | Require |
| Allow insecure HTTP | Player > Other Settings | Always allowed (the backend is reached over plain HTTP in the LAN) |

`ArBootstrap.cs` and the Android permission code are compiled whenever the active build target is Android, including in the Editor. Missing XR packages therefore surface as compile errors after switching platform, not at build time.

## 3. Installation

1. Add the package dependencies (section 2.2) and wait for compilation to finish.
2. Import `LiveKitHost.unitypackage` (Assets > Import Package > Custom Package).
3. Apply the project settings (section 2.3).
4. Add `Prefabs/LiveKitHost.prefab` to the scene that should host the lobby.
5. If the head camera is not tagged `MainCamera`, assign it to `ArBootstrap > Target Camera`.

## 4. Configuration

### 4.1 LobbyHost

| Field | Default in prefab | Description |
|---|---|---|
| Backend Url | `http://192.168.1.100:5250` | LiveKitApp backend base URL |
| Livekit Url Override | `ws://192.168.1.100:7880` | LiveKit URL used instead of the one returned by the backend. The backend returns the browser URL (`wss://...:7443`, behind Caddy); the headset connects to LiveKit directly. Leave empty to use the backend value. |
| User Id | empty | LiveKit identity. A GUID is generated at startup when empty. |
| Display Name | empty | Name shown to operators. A GUID is generated at startup when empty. |
| Connect On Start | enabled | Calls `StartHosting()` from `Start()` |
| Stream Compositor | `StreamCompositor` on the same object | Source of the published video. Takes precedence over Camera Source. |
| Camera Source | `ArBootstrap` on the same object | Used only without a `StreamCompositor`: publishes the raw camera image, without virtual content. Without either component, the Unity screen is published. |

To start the lobby from code, disable Connect On Start and call:

```csharp
StartCoroutine(lobbyHost.StartHosting());
```

The call is a no-op when already connected. Destroying the component disconnects from the room.

### 4.2 ArBootstrap

| Field | Default in prefab | Description |
|---|---|---|
| Target Camera | empty (`Camera.main`) | Head camera |
| Setup Passthrough Camera | disabled | When enabled: transparent clear color, HDR off, post-processing off, near clip 0.05, adds `ARCameraManager` and a `TrackedPoseDriver` bound to `<XRHMD>/centerEye*`. Enable only if the project has no XR rig of its own. |
| Capture Camera Image | enabled | Copies each camera frame to `CameraTexture` (RGBA32) |
| Flip Vertically | enabled | Flips the camera image before publication. Required on Quest 3: `XRCpuImage.Transformation` has no effect on the orientation of the received video. |

`ArBootstrap` acts only in the Android player. It creates an `ARSession` only if the scene has none, and adds an `ARCameraManager` to the head camera only if it is missing. Disabling the `ARCameraManager` (through `SetPassthroughActive(false)`) turns passthrough off and stops the camera image.

### 4.3 StreamCompositor

| Field | Default | Description |
|---|---|---|
| Initial Mode | AR | Mode at startup |
| Control Headset View | enabled | `SetMode` also switches what the wearer sees: passthrough on and transparent head camera background in AR, passthrough off and opaque background (skybox, or VR Background Color) in VR. Disable if the application manages its own view; subscribe to `ModeChanged` instead. |
| Head Camera | empty (`Camera.main`) | Head camera; the stream camera is created as its child |
| Camera Source | `ArBootstrap` on the same object | Real camera image for AR |
| Output Size | 1280 x 960 | Resolution of the published video. Use the aspect ratio of the RGB camera; a warning is logged when they differ. |
| Frame Rate | 30 | Render and composition rate of the stream, independent of the headset frame rate |
| Virtual Layers | Everything | Layers rendered into the stream |
| AR Camera Position Offset / Rotation Offset | zero | Pose of the RGB camera relative to the head camera. Not exposed by the Meta OpenXR provider: must be calibrated (section 5.1). |
| AR Fallback Vertical Fov | 60 | Used until the camera intrinsics are available; then the field of view is computed from the intrinsics |
| VR Vertical Fov | 90 | Field of view of the stream in VR |
| VR Background Color | black | Background in VR when the scene has no skybox |

Public API:

```csharp
public void SetMode(HeadsetMode mode);        // HeadsetMode.AR or HeadsetMode.VR
public HeadsetMode Mode { get; }
public event Action<HeadsetMode> ModeChanged;
public RenderTexture OutputTexture { get; }   // texture published by LobbyHost
```

Switching mode does not republish the LiveKit track; operators see the change without interruption.

## 5. Runtime behaviour

Startup sequence on the headset:

1. `ArBootstrap` requests `horizonos.permission.HEADSET_CAMERA`.
2. `LobbyHost` calls `POST {Backend Url}/rooms` and connects to the returned room.
3. `LobbyHost` waits for the camera permission request to close (Android handles one permission request at a time), then requests `RECORD_AUDIO`.
4. Audio track `host-mic` is published (source `microphone`, WebRTC echo cancellation, noise suppression, AGC).
5. Video track `host-screen` is published.

| Video property | Value |
|---|---|
| Content | `StreamCompositor` output: in AR, camera image with the virtual layer composited on top; in VR, the virtual scene from the head. Without a compositor: raw camera image, or the Unity screen. |
| Resolution | `StreamCompositor` Output Size (default 1280 x 960) |
| LiveKit source | `screen_share` (the host token does not allow `camera`) |
| Encoding | 30 fps max, 3 Mbps max, no simulcast |

Operator audio is played back automatically through the native WebRTC audio device.

The stream camera renders the scene a second time at the stream frame rate (mono, Output Size). Keep Output Size and Frame Rate as low as acceptable on Quest.

### 5.1 AR alignment calibration

The virtual layer is rendered from the head camera displaced by AR Camera Position Offset and rotated by AR Camera Rotation Offset, with the vertical field of view of the RGB camera. The Meta OpenXR provider exposes the intrinsics but not the camera pose, so the offset must be measured:

1. Place a virtual object on a recognizable real reference (for example a table corner) while in AR.
2. Compare its position in the operator video with the real reference.
3. Adjust the offsets (meters and degrees, in head-camera space) until they match at the working distance.

Residual misalignment that grows with distance indicates a rotation error; constant misalignment indicates a position error.

## 6. Backend contract

`POST {Backend Url}/rooms`, no authentication.

Request:

```json
{ "userId": "<User Id>", "displayName": "<Display Name>" }
```

Response `200 OK`:

```json
{
  "roomName": "af8f807e-2720-4ab1-aab3-76245d2bc37e",
  "connection": { "token": "<LiveKit JWT>", "url": "wss://192.168.1.100:7443" }
}
```

The room is closed 30 s after creation if nobody joins, and 180 s after the last participant leaves.

## 7. Troubleshooting

| Symptom (log prefix `[LobbyHost]` / `[ArBootstrap]`) | Cause |
|---|---|
| `Creazione lobby fallita: ...` | Backend unreachable from the headset, wrong Backend Url, or HTTP blocked by the insecure HTTP setting |
| `Connessione a ... fallita` | LiveKit unreachable; check Livekit Url Override and that UDP 7882 / TCP 7881 are open |
| `Permesso camera non concesso` | Camera permission denied; re-enable it in the headset app settings |
| `Nessuna immagine dalla camera: pubblico lo schermo` | No camera frame within 30 s: permission denied, OpenXR camera feature disabled, or no `ARCameraManager` running |
| `Nessuna camera` | No `Target Camera` assigned and no camera tagged `MainCamera` |
| `Aspect della camera ... diverso dall'uscita` | Output Size aspect differs from the RGB camera; the camera image is stretched |
| Virtual objects offset from the real world in AR | AR offsets not calibrated (section 5.1) |
| Black background in AR | No camera frame: passthrough off, permission denied, or camera not started yet |
