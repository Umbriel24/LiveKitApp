# LiveKitApp

Real-time audio/video link between a Meta Quest headset (Unity) and browser-based operators, built on LiveKit.

## Contents

1. [Overview](#1-overview)
2. [Repository layout](#2-repository-layout)
3. [Getting started](#3-getting-started)
4. [Configuration](#4-configuration)
5. [REST API](#5-rest-api)
6. [Unity integration](#6-unity-integration)
7. [Known limitations](#7-known-limitations)

---

## 1. Overview

| Component | Role |
|---|---|
| Headset (Unity, Android) | Creates a lobby through the backend, joins it as host and publishes the passthrough camera feed and microphone. |
| Backend (ASP.NET Core, .NET 10) | Creates LiveKit rooms, issues LiveKit access tokens, authenticates browser operators, manages operator accounts. |
| Frontend (React, Vite) | Operator console: sign-in, list of active rooms, join, receive video, two-way audio, user administration. |
| LiveKit server | WebRTC SFU. |
| SQL Server | ASP.NET Identity store. |
| Caddy (optional) | TLS termination for LAN deployments. |

Request flow:

```
Headset  --POST /rooms------------------>  Backend  --RoomService API-->  LiveKit
Headset  <--host token + LiveKit URL-----  Backend
Headset  ==WebRTC (video, audio)================================>  LiveKit

Browser  --POST /auth/login, GET /rooms,
           GET /token (Bearer)---------->  Backend
Browser  ==WebRTC (audio)<=============>  LiveKit  <=== video/audio from headset
```

LiveKit API credentials are held by the backend only. Clients receive short-lived LiveKit JWTs scoped to a single room.

## 2. Repository layout

| Path | Content |
|---|---|
| `backend/` | ASP.NET Core minimal API, ASP.NET Identity, EF Core (SQL Server) |
| `frontend/` | React + Vite operator console (`livekit-client`, `@livekit/components-react`) |
| `Unity/Demo-Livekit/` | Unity project for the headset; `Assets/LiveKitHost/` is the distributable integration |
| `compose.yaml` | LiveKit, backend, frontend, SQL Server, Caddy (profile `vm`) |
| `Caddyfile` | Reverse proxy configuration for the `vm` profile |
| `.env.example` | Template for the environment file used by Docker Compose |

## 3. Getting started

### 3.1 Prerequisites

- Docker Desktop (Compose v2)
- .NET 10 SDK, Node.js 20+ (local development only)
- Unity 6000.3.21f1 with Android Build Support (headset only)

### 3.2 Run with Docker Compose

```bash
cp .env.example .env
# set the values described in section 4
docker compose up -d --build
```

| Service | Address |
|---|---|
| Frontend | http://localhost:5173 |
| Backend | http://localhost:5250 |
| LiveKit | ws://localhost:7880 (UDP 7882, TCP 7881) |
| SQL Server | localhost:1433 |

On startup the backend applies pending EF Core migrations, creates the `Admin` role and creates the account defined by `ADMIN_EMAIL` / `ADMIN_PASSWORD` with that role, if it does not already exist. If the password does not satisfy the password policy, the error is logged and the backend starts without the account. Further accounts are created by an administrator from the console (Gestione utenti) or through `/admin/users`. The backend container starts only after the SQL Server health check succeeds.

### 3.3 LAN deployment (HTTPS)

Browsers expose microphone access and WebRTC only in a secure context. For access from other machines, start the `vm` profile, which adds Caddy with an internal CA:

```bash
docker compose --profile vm up -d --build
```

| Endpoint | Upstream |
|---|---|
| `https://<HOST_IP>` | frontend |
| `https://<HOST_IP>:8443` | backend |
| `wss://<HOST_IP>:7443` | LiveKit signaling |

Required changes:

- `Caddyfile`: replace `192.168.1.100` with the host IP.
- `.env`: set `NODE_IP=<HOST_IP>`, `VITE_API_URL=https://<HOST_IP>:8443`, `LIVEKIT_PUBLIC_URL=wss://<HOST_IP>:7443`.

The Caddy root certificate is not publicly trusted. Each client must either trust it or accept the certificate on all three ports.

### 3.4 Run the backend outside Docker

`appsettings.Development.json` targets LiveKit and SQL Server on `localhost`. Secrets are read from user secrets:

```bash
cd backend
dotnet user-secrets set "Livekit:ApiKey" "<key>"
dotnet user-secrets set "Livekit:ApiSecret" "<secret>"
dotnet user-secrets set "DatabasePassword" "<sa password>"
dotnet user-secrets set "Seed:AdminEmail" "<email>"
dotnet user-secrets set "Seed:AdminPassword" "<password>"
dotnet run
```

`backend/LiveKitApp.Backend.http` contains sample requests for every endpoint.

## 4. Configuration

### 4.1 Environment file (`.env`)

| Variable | Required | Description |
|---|---|---|
| `LIVEKIT_API_KEY` | Yes | LiveKit API key, shared by LiveKit and backend. |
| `LIVEKIT_API_SECRET` | Yes | LiveKit API secret, minimum 32 characters. |
| `NODE_IP` | LAN only | IP advertised by LiveKit in ICE candidates. Default `127.0.0.1`. |
| `LIVEKIT_INTERNAL_URL` | No | URL used by the backend to reach LiveKit. Default `http://livekit:7880`. |
| `LIVEKIT_PUBLIC_URL` | Yes | LiveKit URL returned to clients. Default `ws://localhost:7880`. |
| `VITE_API_URL` | Yes | Backend URL as seen by the browser. Embedded at build time. |
| `MSSQL_SA_PASSWORD` | Yes | SQL Server `sa` password (SQL Server complexity policy applies). |
| `MSSQL_IMAGE` | No | SQL Server image. Default `mcr.microsoft.com/mssql/server:2022-latest`. |
| `MSSQL_PRODUCT_ID` | No | SQL Server edition. Default `Developer`. |
| `MSSQL_PORT` | No | Host port for SQL Server. Default `1433`. |
| `ADMIN_EMAIL` | First start | Email of the administrator account created at startup. |
| `ADMIN_PASSWORD` | First start | Password of that account. ASP.NET Identity defaults: at least 6 characters, one uppercase, one lowercase, one digit, one non-alphanumeric. |

### 4.2 Backend settings

| Key | Source | Description |
|---|---|---|
| `Livekit:ApiKey`, `Livekit:ApiSecret` | env / user secrets | LiveKit credentials |
| `Livekit:InternalUrl` | env / appsettings | Server-to-server LiveKit URL |
| `Livekit:PublicUrl` | env / appsettings | LiveKit URL returned in token responses |
| `ConnectionStrings:DefaultConnection` | env / appsettings | SQL Server connection string, without password |
| `DatabasePassword` | env / user secrets | SQL Server password, merged into the connection string |
| `Seed:AdminEmail`, `Seed:AdminPassword` | env / user secrets | Initial administrator account. If unset, no account is created and a warning is logged. |

## 5. REST API

Base URL: `http://localhost:5250` (or `https://<HOST_IP>:8443` behind Caddy). All bodies are JSON with camelCase property names.

### 5.1 Authentication

Operator endpoints require `Authorization: Bearer <accessToken>`, obtained from `POST /auth/login`. Requests without a valid token receive `401 Unauthorized`; requests to `/admin/*` from a user without the `Admin` role receive `403 Forbidden`. There is no self-registration endpoint; accounts are created by an administrator.

| Method | Path | Authentication | Client |
|---|---|---|---|
| POST | `/auth/login` | None | Browser |
| POST | `/auth/refresh` | None | Browser |
| GET | `/auth/me` | Bearer | Browser |
| GET | `/rooms` | Bearer | Browser |
| GET | `/token` | Bearer | Browser |
| POST | `/rooms` | None | Headset |
| GET | `/admin/users` | Bearer, role `Admin` | Browser |
| POST | `/admin/users` | Bearer, role `Admin` | Browser |
| PUT | `/admin/users/{id}/password` | Bearer, role `Admin` | Browser |
| DELETE | `/admin/users/{id}` | Bearer, role `Admin` | Browser |

### 5.2 POST /auth/login

Authenticates an operator.

Request:

```json
{ "email": "operator@example.com", "password": "********" }
```

Response `200 OK`:

```json
{
  "tokenType": "Bearer",
  "accessToken": "CfDJ8...",
  "expiresIn": 3600,
  "refreshToken": "CfDJ8..."
}
```

| Status | Condition |
|---|---|
| 200 | Valid credentials |
| 401 | Invalid credentials (`detail`: "Credenziali non valide") or account locked (`detail`: "Account bloccato temporaneamente") |

Notes:

- `accessToken` is an opaque ASP.NET Identity bearer token, not a JWT. Lifetime: `expiresIn` seconds (1 hour).
- `refreshToken` lifetime: 14 days.
- Lockout: 5 failed attempts lock the account for 5 minutes.

### 5.3 POST /auth/refresh

Exchanges a refresh token for a new token pair.

Request:

```json
{ "refreshToken": "CfDJ8..." }
```

Response: same as `/auth/login`. Returns `401` if the refresh token is expired, invalid, or the user's security stamp has changed.

### 5.4 GET /auth/me

Returns the authenticated operator.

Response `200 OK`:

```json
{ "email": "operator@example.com", "name": "operator@example.com", "isAdmin": false }
```

### 5.5 GET /rooms

Lists active LiveKit rooms.

Response `200 OK`:

```json
[
  { "sid": "RM_wTJJTrYDikMH", "name": "af8f807e-2720-4ab1-aab3-76245d2bc37e", "numParticipant": 1 }
]
```

| Field | Description |
|---|---|
| `sid` | LiveKit room SID |
| `name` | Room name, a GUID generated by the backend. Used as `room` in `GET /token`. |
| `numParticipant` | Current participant count |

### 5.6 GET /token

Issues a LiveKit viewer token for the authenticated operator.

| Query parameter | Required | Description |
|---|---|---|
| `room` | Yes | Room name from `GET /rooms` |

Response `200 OK`:

```json
{ "token": "eyJhbGciOiJIUzI1NiIs...", "url": "ws://localhost:7880" }
```

Token properties:

| Property | Value |
|---|---|
| Identity | `<userId>:<8 hex chars>`, unique per request so the same operator can join from multiple sessions |
| Name | Operator user name (email) |
| Grants | `roomJoin` on `room`, `canSubscribe`, `canPublishSources: ["microphone"]` |
| Lifetime | 6 hours |

The backend does not verify that the room exists.

### 5.7 POST /rooms

Creates a lobby and returns a host token. Intended for the headset. This endpoint is currently unauthenticated (see section 7).

Request:

```json
{ "userId": "headset-01", "displayName": "Headset A" }
```

| Field | Description |
|---|---|
| `userId` | LiveKit identity of the host |
| `displayName` | Participant name; also stored in room metadata as `{"displayName": "..."}` |

Response `200 OK`:

```json
{
  "roomName": "af8f807e-2720-4ab1-aab3-76245d2bc37e",
  "connection": { "token": "eyJhbGciOiJIUzI1NiIs...", "url": "ws://localhost:7880" }
}
```

Room and token properties:

| Property | Value |
|---|---|
| Room name | New GUID |
| `EmptyTimeout` | 30 s (room closed if nobody joins) |
| `DepartureTimeout` | 180 s (room closed after the last participant leaves) |
| Host grants | `roomJoin`, `canSubscribe`, `canPublishSources: ["microphone", "screen_share"]` |

A track published with source `camera` is rejected by LiveKit under this grant.

### 5.8 GET /admin/users

Lists all accounts.

Response `200 OK`:

```json
[
  { "id": "23ed5dbc-110d-4e65-8ad0-49f469c2a286", "email": "admin@example.com", "isAdmin": true, "isLockedOut": false }
]
```

### 5.9 POST /admin/users

Creates an account. The email is also used as user name.

Request:

```json
{ "email": "operator@example.com", "password": "********", "isAdmin": false }
```

| Status | Condition |
|---|---|
| 201 | Account created. Body: the new account, as in `GET /admin/users`. |
| 400 | Password policy or email validation failed. `ValidationProblem` body with one entry per Identity error code. |
| 409 | An account with the same email already exists |

### 5.10 PUT /admin/users/{id}/password

Sets a new password and clears any lockout.

Request:

```json
{ "password": "********" }
```

| Status | Condition |
|---|---|
| 204 | Password changed |
| 400 | Password policy not satisfied (`ValidationProblem`) |
| 404 | Unknown id |

The security stamp is regenerated: existing refresh tokens are rejected. Access tokens already issued remain valid until they expire (at most 1 hour).

### 5.11 DELETE /admin/users/{id}

Deletes an account.

| Status | Condition |
|---|---|
| 204 | Account deleted |
| 400 | The caller attempted to delete their own account |
| 404 | Unknown id |

Access tokens already issued to the deleted account remain valid until they expire (at most 1 hour); refresh is rejected.

### 5.12 Errors

| Status | Cause |
|---|---|
| 400 | Missing query parameter, malformed body, or validation failure |
| 401 | Missing, expired or invalid bearer token |
| 403 | Authenticated user without the required role |
| 409 | Conflict with an existing resource |
| 500 | LiveKit unreachable or API key/secret mismatch (`/rooms`) |

## 6. Unity integration

### 6.1 Requirements

| Item | Value |
|---|---|
| Editor | Unity 6000.3.21f1, Universal Render Pipeline |
| Target | Android, ARM64, Meta Quest 3 / 3S |
| Minimum API level | 32 (Android 12L) |
| LiveKit SDK | `io.livekit.livekit-sdk`, Git dependency pinned to commit `356bf5dfe079fd981cd514271b32d6cfe5d5516f` |
| XR | `com.unity.xr.openxr` 1.16.1, `com.unity.xr.meta-openxr` 2.7.0 |
| Input | `com.unity.inputsystem` 1.20.0 |
| Runtime permissions | `horizonos.permission.HEADSET_CAMERA`, `android.permission.RECORD_AUDIO` |

### 6.2 Files

| Path | Purpose |
|---|---|
| `Assets/LiveKitHost/` | Distributable integration, also exported as `LiveKitHost.unitypackage`. Includes its own integration guide (`Assets/LiveKitHost/README.md`). |
| `Assets/LiveKitHost/Runtime/LobbyHost.cs` | Lobby lifecycle: create, connect, publish audio and video |
| `Assets/LiveKitHost/Runtime/LobbyApiClient.cs` | HTTP client for `POST /rooms` and DTOs matching the backend contracts |
| `Assets/LiveKitHost/Runtime/ArBootstrap.cs` | Headset camera permission and image capture, optional passthrough camera setup |
| `Assets/LiveKitHost/Prefabs/LiveKitHost.prefab` | `LobbyHost` + `ArBootstrap`, configured for the shared backend |
| `Assets/Editor/LiveKitHostExporter.cs` | Menu `Tools > LiveKit Host > Esporta pacchetto`; not part of the package |
| `Assets/Scripts/DemoCube.cs` | Demo object, not part of the package |
| `Assets/XR/` | OpenXR loader and Meta Quest feature settings of the demo project |

All runtime types are in the `LiveKitHost` namespace.

### 6.3 Exporting the package

From the Editor: `Tools > LiveKit Host > Esporta pacchetto`. From the command line, with the project closed:

```bash
Unity.exe -batchmode -quit -projectPath Unity/Demo-Livekit -buildTarget Android   -executeMethod LiveKitHostExporter.Export
```

Output: `Unity/Demo-Livekit/Exports/LiveKitHost.unitypackage` (ignored by Git). The prefab is created on first export and is not overwritten afterwards.

The package contains only `Assets/LiveKitHost`. Package dependencies and project settings must be applied in the target project as described in `Assets/LiveKitHost/README.md`.

### 6.4 Components

`LobbyHost` serialized fields:

| Field | Type | Description |
|---|---|---|
| `backendUrl` | string | Backend base URL, e.g. `http://192.168.1.100:5250` |
| `livekitUrlOverride` | string | Optional. Replaces the LiveKit URL returned by the backend. Used when the headset connects to LiveKit directly (`ws://<HOST_IP>:7880`) while browsers go through Caddy. |
| `userId` | string | LiveKit identity. A GUID is generated when empty. |
| `displayName` | string | Name shown to operators. A GUID is generated when empty. |
| `connectOnStart` | bool | Calls `StartHosting()` from `Start()` |
| `cameraSource` | ArBootstrap | Headset camera source. Defaults to the `ArBootstrap` on the same GameObject; without one, the Unity screen is published. |

`ArBootstrap` serialized fields:

| Field | Type | Description |
|---|---|---|
| `targetCamera` | Camera | Head camera; `Camera.main` when empty |
| `setupPassthroughCamera` | bool | Transparent clear color, HDR and post-processing off, near clip 0.05, `ARCameraManager` and `TrackedPoseDriver` on the head camera. Enabled in the demo scene, disabled in the prefab. |
| `captureCameraImage` | bool | Copies each camera frame to `CameraTexture` (RGBA32) |

`ArBootstrap` acts only in the Android player. It creates an `ARSession` and an `ARCameraManager` only if missing. No component is created automatically: both must be present in the scene (the demo scene has them on the `LobbyHost` object).

Startup sequence:

1. `ArBootstrap` requests `horizonos.permission.HEADSET_CAMERA`.
2. `LobbyHost` calls `POST /rooms` and connects with the returned URL and token.
3. `LobbyHost` waits for the camera permission request to close (Android processes one request at a time), then requests the microphone.
4. Audio track `host-mic` is published (`SourceMicrophone`, native WebRTC echo cancellation, noise suppression, AGC).
5. Video track `host-screen` is published.

Video track:

| Property | Value |
|---|---|
| Track name | `host-screen` |
| Source | `SourceScreenshare` (the host grant does not include `camera`) |
| Content on device | Headset camera image from `ArBootstrap.CameraTexture` |
| Fallback | Unity screen (`ScreenVideoSource`) in the Editor, without an active `ArBootstrap`, or if no camera frame arrives within 30 s |
| Encoding | 30 fps max, 3 Mbps max, no simulcast |

Subscribers must handle the video as a screen-share track. Remote audio is played back by `PlatformAudio`; `OnDestroy` disconnects and releases all sources.

## 7. Known limitations

| Area | Limitation |
|---|---|
| Headset authentication | `POST /rooms` is unauthenticated; any client reaching the backend can obtain a host token. Per-device keys (`Devices` table) are planned. |
| Account management | Single `Admin` role. No account disabling (only deletion), no self-service password change, no audit log. |
| Token revocation | Access tokens are not revoked on password reset or account deletion; they expire within 1 hour. |
| CORS | Any origin is allowed. Restrict before production. |
| Hard-coded addresses | `192.168.1.100` in `Caddyfile`, in the Unity demo scene and in the `LiveKitHost` prefab (`backendUrl`, `livekitUrlOverride`). |
| Room naming | `GET /rooms` does not return the headset `displayName`; the console shows the room GUID. |
| Token storage | The frontend keeps the tokens in `sessionStorage`, or in `localStorage` when "Ricordami" is selected at sign-in (persistent for the 14-day refresh token lifetime, renewed on use). Tokens in browser storage are readable by scripts on the page. |
