# LiveKitApp

[![CI](https://github.com/Umbriel24/LiveKitApp/actions/workflows/ci.yml/badge.svg)](https://github.com/Umbriel24/LiveKitApp/actions/workflows/ci.yml)

LiveKitApp connects a Meta Quest 3 headset to a web browser with live video and two-way audio. The person wearing the headset streams what they see, and an operator watches from the browser and talks with them.

I built it because we needed this at work: someone at a desk had to see through the headset and guide the person wearing it. The stream works in AR, where virtual objects appear on top of the real world, and in VR.

```mermaid
flowchart LR
    quest["Meta Quest 3<br/>Unity"]
    browser["Operator console<br/>React"]
    api["Backend<br/>ASP.NET Core"]
    db[("SQL Server")]
    livekit["LiveKit<br/>WebRTC server"]

    quest -- "create room" --> api
    browser -- "sign in, get token" --> api
    api --> db
    api -- "manage rooms" --> livekit
    quest <== "video out, audio both ways" ==> livekit
    browser <== "video in, audio both ways" ==> livekit
```

| Part | Built with |
|---|---|
| Headset | Unity 6, C#, OpenXR, AR Foundation, LiveKit Unity SDK |
| Backend | .NET 10, ASP.NET Core, Identity, EF Core, SQL Server |
| Web console | React, TypeScript, Vite |
| Infrastructure | Docker Compose, Caddy, GitHub Actions |

The parts I would look at first:

- [`StreamCompositor.cs`](Unity/Demo-Livekit/Assets/LiveKitHost/Runtime/StreamCompositor.cs) combines the headset camera with the virtual objects, and switches between AR and VR without interrupting the video.
- [`TokenFactory.cs`](backend/Services/TokenFactory.cs) decides what each client can do. The LiveKit keys stay on the backend, and an operator can only publish a microphone.
- [`api.ts`](frontend/src/services/api.ts) keeps the operator signed in, with a single token refresh even when several requests expire together.

## Installation

You need Docker with Compose v2. The headset is optional: two people can also use it from two browsers.

```bash
git clone https://github.com/Umbriel24/LiveKitApp.git
cd LiveKitApp
cp .env.example .env
```

All the settings are in `.env`. Three of them are empty and you must fill them in:

| Variable | What to put |
|---|---|
| `MSSQL_SA_PASSWORD` | A password for the database: at least 8 characters, with upper and lower case letters, a number and a symbol |
| `ADMIN_EMAIL` | The email you will use to sign in as admin |
| `ADMIN_PASSWORD` | The admin password: at least 6 characters, with upper and lower case letters, a number and a symbol |

The other values already work if everything runs on one computer. Start it with:

```bash
docker compose up -d --build
```

The console is at http://localhost:5173 and the API at http://localhost:5250.

### Using it from other computers

Browsers only allow the microphone on `localhost` or over HTTPS, so on a local network you also need to change these values. Replace `<IP>` with the address of the computer running Docker:

| Variable | Value |
|---|---|
| `NODE_IP` | `<IP>` |
| `VITE_API_URL` | `https://<IP>:8443` |
| `LIVEKIT_PUBLIC_URL` | `wss://<IP>:7443` |
| `FRONTEND_ORIGIN` | `https://<IP>` |
| `LIVEKIT_API_KEY` | A name of your choice |
| `LIVEKIT_API_SECRET` | A random string of at least 32 characters, for example from `openssl rand -hex 32` |

Then start it with the `vm` profile, which adds HTTPS:

```bash
docker compose --profile vm up -d --build
```

Open the firewall for TCP ports 443, 8443, 7443 and 7881, and UDP port 7882. The certificate is self-signed, so on each computer open `https://<IP>:8443` and `https://<IP>:7443` once and accept it, then go to `https://<IP>`.

## Usage

**From the browser.** Sign in with the admin account, pick a room from the list and allow the microphone. Admins can create the other accounts from "Gestione utenti". The interface is in Italian.

**From two browsers.** One person presses "Crea lobby (host)" and then "Share screen". The other signs in, picks that room and sees the shared screen. Both can talk. An empty room stays in the list for up to three minutes, so choose the one with someone in it.

**From the headset.** Open `Unity/Demo-Livekit` with Unity 6000.3.21f1, select the `LobbyHost` object in `SampleScene` and set these fields, where `<IP>` is the computer running Docker:

| Field | Value |
|---|---|
| `Backend Url` | `http://<IP>:5250` |
| `Livekit Url Override` | `ws://<IP>:7880` |
| `Display Name` | The name operators will see in the room list |

Set `NODE_IP=<IP>` in `.env` too, open TCP ports 5250 and 7880, then build for Android. The headset creates its room when the app starts, and button A on the right controller switches between AR and VR. The [manual](docs/manuale.md#7-visore-unity) (in Italian) has the full setup.

**In another Unity project.** The headset code is a separate package with [its own guide](Unity/Demo-Livekit/Assets/LiveKitHost/README.md).

**Running the tests.** With the .NET 10 SDK installed:

```bash
dotnet test tests/LiveKitApp.Backend.Tests
```

They cover the backend only. I check the console and the headset by hand.

## Examples

<!-- Screenshots: put the images in docs/images/ and add them here, e.g.
![AR stream seen from the operator console](docs/images/console.png)
-->

**Try it without a headset**

1. Sign in, press "Crea lobby (host)", then "Share screen". The browser now takes the place of the headset.
2. Open a private window or another browser, sign in (the same account works) and join the room from the list.
3. The second window shows the shared screen, and the two can talk. On a single computer, use headphones to avoid echo.

**Create a room from the command line**, as the headset does:

```bash
curl -X POST http://localhost:5250/rooms \
  -H "Content-Type: application/json" \
  -d '{"userId": "headset-01", "displayName": "Headset A"}'
```

```json
{
  "roomName": "af8f807e-2720-4ab1-aab3-76245d2bc37e",
  "connection": { "token": "eyJhbGciOi...", "url": "ws://localhost:7880" }
}
```

This endpoint does not require a login yet, so don't expose the backend to the internet as it is. Giving each headset its own key is the next step. The manual lists the [full API](docs/manuale.md#9-api-rest) and the other [known limits](docs/manuale.md#11-limiti-noti).

## License

[MIT](LICENSE): you can use, modify and share the code, as long as you keep the copyright notice.

## Contact

I'm Umberto, and I designed and developed this project. For questions, open an [issue](https://github.com/Umbriel24/LiveKitApp/issues) or find me on GitHub as [Umbriel24](https://github.com/Umbriel24).
