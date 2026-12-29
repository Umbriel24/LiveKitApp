# LiveKitApp

[![CI](https://github.com/Umbriel24/LiveKitApp/actions/workflows/ci.yml/badge.svg)](https://github.com/Umbriel24/LiveKitApp/actions/workflows/ci.yml)

Real-time audio and video between a Meta Quest 3 headset and operators in a web browser, built on [LiveKit](https://livekit.io) (WebRTC).

The headset opens a room and streams what its wearer sees: the real world with virtual objects on top in AR, or the virtual scene in VR. Operators sign in from the browser, pick a room, watch the stream and talk with the wearer.

I designed and developed this project to meet a need at work: Unity client, backend, web console and Docker setup.

<!-- Demo: add screenshots or a GIF to docs/images/ and link them here, e.g.
![Operator console showing the AR stream](docs/images/console.png)
-->

## Architecture

```mermaid
flowchart LR
    quest["Meta Quest 3<br/>Unity"]
    browser["Operator console<br/>React"]
    api["Backend<br/>ASP.NET Core"]
    db[("SQL Server")]
    livekit["LiveKit<br/>WebRTC server"]

    quest -- "create room" --> api
    browser -- "sign in, list rooms, get token" --> api
    api --> db
    api -- "room management" --> livekit
    quest <== "video out, audio both ways" ==> livekit
    browser <== "video in, audio both ways" ==> livekit
```

| Part | Technologies |
|---|---|
| Headset | Unity 6, C#, URP, OpenXR, AR Foundation, LiveKit Unity SDK |
| Backend | .NET 10, ASP.NET Core minimal APIs, ASP.NET Identity, EF Core, SQL Server |
| Web console | React 18, TypeScript, Vite, LiveKit React components |
| Infrastructure | Docker Compose, Caddy (HTTPS on the local network), GitHub Actions |

## Technical highlights

- **Switching between AR and VR without interrupting the stream.** Both modes are drawn into the same render texture, so the published video track never changes. In AR, the headset camera image is combined with a second render of the virtual objects, using the field of view of the physical camera. See [`StreamCompositor.cs`](Unity/Demo-Livekit/Assets/LiveKitHost/Runtime/StreamCompositor.cs).
- **Permissions set by the server.** LiveKit credentials never leave the backend. Each client receives a token for a single room: the headset can publish its microphone and video, an operator only a microphone. See [`TokenFactory.cs`](backend/Services/TokenFactory.cs).
- **Operator identity comes from the login.** The browser cannot choose its own name or ID. The same operator can join from several tabs without being disconnected. See [`TokenEndpoints.cs`](backend/EndPoints/TokenEndpoints.cs).
- **One token refresh at a time.** When several requests find an expired session, they share a single refresh call. See [`api.ts`](frontend/src/services/api.ts).
- **Reusable Unity package.** The headset components live in one folder that can be exported and added to other projects. See the [LiveKitHost guide](Unity/Demo-Livekit/Assets/LiveKitHost/README.md).

## Try it without a headset

You need Docker with Compose v2.

```bash
git clone https://github.com/Umbriel24/LiveKitApp.git
cd LiveKitApp
cp .env.example .env
```

Fill in the three empty values in `.env`: `MSSQL_SA_PASSWORD`, `ADMIN_EMAIL` and `ADMIN_PASSWORD`. Both passwords need upper and lower case letters, a number and a symbol; the SQL Server one needs at least 8 characters. Then start everything:

```bash
docker compose up -d --build
```

1. Open http://localhost:5173 and sign in with the admin account.
2. Select **Crea lobby (host)** and share your screen: this follows the same steps as the headset.
3. Sign in from a second browser window and join the room from the list.

The interface is in Italian. The [full manual](docs/manuale.md), also in Italian, covers headset setup, access from other computers, configuration and the REST API.

## Tests

```bash
dotnet test tests/LiveKitApp.Backend.Tests
```

The tests start the real API in memory, with SQLite in place of SQL Server. They cover token permissions, sign-in, admin-only endpoints and CORS. GitHub Actions runs them on every push to `master`, along with the frontend build.

## Known limitations

- Creating a room does not require authentication yet. Per-device keys are planned; the database table for them already exists.
- After a password change or account deletion, an access token already issued stays valid for up to one hour.
- The alignment between virtual objects and the camera image must be calibrated by hand on each device.
- The frontend and the Unity client have no automated tests.
