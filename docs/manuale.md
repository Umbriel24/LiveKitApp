# LiveKitApp: manuale

Guida completa a installazione, configurazione e API. Per una presentazione del progetto vedere il [README](../README.md).

Collegamento audio/video in tempo reale tra un visore Meta Quest (Unity) e operatori che usano il browser, basato su LiveKit.

Il visore crea una stanza e trasmette in prima persona ciò che vede chi lo indossa: mondo reale con oggetti virtuali in AR, scena virtuale in VR. Gli operatori accedono dal browser, scelgono la stanza, guardano il video e parlano con chi indossa il visore.

## Indice

1. [Panoramica](#1-panoramica)
2. [Struttura del repository](#2-struttura-del-repository)
3. [Avvio rapido](#3-avvio-rapido)
4. [Accesso dalla rete locale (HTTPS)](#4-accesso-dalla-rete-locale-https)
5. [Sviluppo in locale](#5-sviluppo-in-locale)
6. [Configurazione](#6-configurazione)
7. [Visore Unity](#7-visore-unity)
8. [Integrazione in un altro progetto Unity](#8-integrazione-in-un-altro-progetto-unity)
9. [API REST](#9-api-rest)
10. [Risoluzione dei problemi](#10-risoluzione-dei-problemi)
11. [Limiti noti](#11-limiti-noti)

---

## 1. Panoramica

| Componente | Ruolo |
|---|---|
| Visore (Unity, Android) | Crea la stanza tramite il backend, entra come host, pubblica video e microfono, riproduce l'audio degli operatori |
| Backend (ASP.NET Core, .NET 10) | Crea le stanze LiveKit, rilascia i token di accesso, autentica gli operatori, gestisce gli account |
| Frontend (React, Vite) | Console degli operatori: accesso, elenco delle stanze, video, audio nei due sensi, gestione utenti |
| LiveKit server | Server WebRTC (SFU) che smista audio e video |
| SQL Server | Account e ruoli (ASP.NET Identity) |
| Caddy (opzionale) | HTTPS per l'accesso dalla rete locale |

Flusso delle richieste:

```
Visore   --POST /rooms------------------>  Backend  --RoomService API-->  LiveKit
Visore   <--token host + URL LiveKit-----  Backend
Visore   ==WebRTC (video, audio)=======================================>  LiveKit

Browser  --POST /auth/login, GET /rooms,
           GET /token (bearer)---------->  Backend
Browser  <=WebRTC (video, audio; invia solo il microfono)=============>  LiveKit
```

Le credenziali API di LiveKit restano nel backend. I client ricevono solo un token JWT valido per una singola stanza.

### Diagrammi

I file `.drawio` si aprono con [app.diagrams.net](https://app.diagrams.net) o con l'estensione draw.io dell'IDE.

| File | Contenuto |
|---|---|
| `architecture.drawio` | Architettura, flusso del visore, flusso dell'operatore |
| `backend/backend.drawio` | Componenti, avvio e richiesta HTTP, database |
| `frontend/frontend.drawio` | Componenti, stati della sessione e della stanza |

## 2. Struttura del repository

| Percorso | Contenuto |
|---|---|
| `backend/` | API ASP.NET Core, ASP.NET Identity, EF Core (SQL Server) |
| `tests/` | Test automatici del backend (xUnit) |
| `frontend/` | Console React + Vite (`livekit-client`, `@livekit/components-react`) |
| `Unity/Demo-Livekit/` | Progetto Unity dimostrativo per il visore |
| `Unity/Demo-Livekit/Assets/LiveKitHost/` | Componenti riutilizzabili in altri progetti Unity, con una guida propria |
| `compose.yaml` | LiveKit, backend, frontend, SQL Server e Caddy (profilo `vm`) |
| `Caddyfile` | Configurazione HTTPS per il profilo `vm` |
| `.env.example` | Modello del file di configurazione `.env` |

## 3. Avvio rapido

Avvia backend, frontend, LiveKit e database su un solo computer. Il visore non è necessario per questa prova.

### 3.1 Requisiti

- Docker con Compose v2 (Docker Desktop su Windows e macOS)
- Git
- Porte libere: 5173, 5250, 7880, 7881, 7882/UDP, 1433

### 3.2 Procedura

1. Scaricare il repository ed entrare nella cartella:

   ```bash
   git clone https://github.com/Umbriel24/LiveKitApp.git
   cd LiveKitApp
   ```

2. Creare il file di configurazione:

   ```bash
   cp .env.example .env
   ```

3. Compilare in `.env` i tre valori lasciati vuoti:

   | Variabile | Valore |
   |---|---|
   | `MSSQL_SA_PASSWORD` | Almeno 8 caratteri, con maiuscole, minuscole, numeri e simboli |
   | `ADMIN_EMAIL` | Email del primo amministratore |
   | `ADMIN_PASSWORD` | Almeno 6 caratteri, con una maiuscola, una minuscola, un numero e un simbolo |

   Gli altri valori sono già adatti all'uso su `localhost`. `LIVEKIT_API_KEY` e `LIVEKIT_API_SECRET` contengono valori di sviluppo pubblici: vanno sostituiti in qualsiasi ambiente raggiungibile da altri.

4. Avviare i servizi:

   ```bash
   docker compose up -d --build
   ```

5. Aprire http://localhost:5173 e accedere con `ADMIN_EMAIL` e `ADMIN_PASSWORD`.

| Servizio | Indirizzo |
|---|---|
| Frontend | http://localhost:5173 |
| Backend | http://localhost:5250 |
| LiveKit | ws://localhost:7880 (media: 7881/TCP, 7882/UDP) |
| SQL Server | localhost:1433 |

All'avvio il backend applica le migration, crea il ruolo `Admin` e l'account amministratore. Non esiste registrazione libera: gli altri account si creano dalla console, in "Gestione utenti".

### 3.3 Verifica senza visore

Il pulsante "Crea lobby (host)" della console segue lo stesso flusso del visore:

1. Accedere e premere "Crea lobby (host)", quindi condividere lo schermo.
2. Aprire una seconda finestra del browser, accedere e selezionare la stanza dall'elenco.
3. La seconda finestra deve mostrare lo schermo condiviso e trasmettere l'audio.

### 3.4 Comandi utili

| Comando | Effetto |
|---|---|
| `docker compose ps` | Stato dei servizi |
| `docker compose logs -f backend` | Log del backend |
| `docker compose down` | Arresto; i dati del database restano |
| `docker compose down -v` | Arresto ed eliminazione dei volumi, compresi tutti gli account |

## 4. Accesso dalla rete locale (HTTPS)

I browser consentono l'uso del microfono solo in un contesto sicuro: `localhost` oppure HTTPS. Per usare la console da altri computer si attiva il profilo `vm`, che aggiunge Caddy con un'autorità di certificazione interna.

1. In `Caddyfile`, sostituire tutte le occorrenze di `192.168.1.100` con l'IP del computer che ospita i servizi.
2. In `.env`, impostare:

   ```bash
   NODE_IP=<IP_HOST>
   VITE_API_URL=https://<IP_HOST>:8443
   LIVEKIT_PUBLIC_URL=wss://<IP_HOST>:7443
   FRONTEND_ORIGIN=https://<IP_HOST>
   ```

3. Avviare con il profilo `vm`:

   ```bash
   docker compose --profile vm up -d --build
   ```

   `--build` è necessario: `VITE_API_URL` viene inserito nel frontend durante la build.

4. Aprire nel firewall le porte della tabella.

| Porta | Uso | Chi la usa |
|---|---|---|
| 443/TCP | Frontend (Caddy) | Browser |
| 8443/TCP | Backend (Caddy) | Browser |
| 7443/TCP | Segnalazione LiveKit (Caddy) | Browser |
| 5250/TCP | Backend, HTTP diretto | Visore |
| 7880/TCP | Segnalazione LiveKit diretta | Visore |
| 7881/TCP, 7882/UDP | Audio e video WebRTC | Browser e visore |

Il certificato di Caddy non è riconosciuto pubblicamente. Su ogni client occorre installare il certificato radice di Caddy, oppure aprire e accettare il certificato su `https://<IP_HOST>`, `https://<IP_HOST>:8443` e `https://<IP_HOST>:7443`.

## 5. Sviluppo in locale

Requisiti aggiuntivi: .NET 10 SDK e Node.js 22 (la versione usata nel Dockerfile).

### 5.1 Backend

`appsettings.Development.json` usa LiveKit e SQL Server su `localhost`, che possono restare in Docker:

```bash
docker compose up -d livekit mssql_db
```

I segreti si leggono dagli user secrets. Chiave, segreto e password devono coincidere con quelli di `.env`:

```bash
cd backend
dotnet user-secrets set "Livekit:ApiKey" "<chiave>"
dotnet user-secrets set "Livekit:ApiSecret" "<segreto>"
dotnet user-secrets set "DatabasePassword" "<password sa>"
dotnet user-secrets set "Seed:AdminEmail" "<email>"
dotnet user-secrets set "Seed:AdminPassword" "<password>"
dotnet run
```

`backend/LiveKitApp.Backend.http` contiene richieste di esempio.

I test non richiedono Docker, SQL Server o LiveKit. Dalla cartella principale:

```bash
dotnet test tests/LiveKitApp.Backend.Tests
```

### 5.2 Frontend

```bash
cd frontend
npm ci
npm run dev
```

Senza `VITE_API_URL` il frontend usa `http://localhost:5250`. `npm run build` esegue il controllo dei tipi e genera i file statici in `dist/`.

## 6. Configurazione

### 6.1 File `.env`

Il file `.env` contiene segreti ed è escluso da Git.

| Variabile | Obbligatoria | Descrizione |
|---|---|---|
| `LIVEKIT_API_KEY` | Sì | Chiave API condivisa tra LiveKit e backend |
| `LIVEKIT_API_SECRET` | Sì | Segreto API, almeno 32 caratteri |
| `NODE_IP` | Solo in rete locale | IP che LiveKit annuncia ai client. Predefinito `127.0.0.1` |
| `LIVEKIT_INTERNAL_URL` | No | URL con cui il backend raggiunge LiveKit. Predefinito `http://livekit:7880` |
| `LIVEKIT_PUBLIC_URL` | Sì | URL di LiveKit restituito ai client. Predefinito `ws://localhost:7880` |
| `VITE_API_URL` | Sì | URL del backend visto dal browser, inserito durante la build |
| `FRONTEND_ORIGIN` | Solo in rete locale | Indirizzo con cui si apre il frontend, senza `/` finale: unica origine accettata dal backend (CORS). Predefinito `http://localhost:5173` |
| `MSSQL_SA_PASSWORD` | Sì | Password dell'utente `sa` di SQL Server |
| `MSSQL_IMAGE` | No | Immagine di SQL Server. Predefinita `mcr.microsoft.com/mssql/server:2022-latest` |
| `MSSQL_PRODUCT_ID` | No | Edizione di SQL Server. Predefinita `Developer` |
| `MSSQL_PORT` | No | Porta di SQL Server sull'host. Predefinita `1433` |
| `ADMIN_EMAIL` | Primo avvio | Email dell'amministratore creato all'avvio |
| `ADMIN_PASSWORD` | Primo avvio | Password dell'amministratore |

`ADMIN_PASSWORD` vale solo per la creazione: se l'account esiste già, modificarla in `.env` non cambia la password.

### 6.2 Impostazioni del backend

| Chiave | Origine | Descrizione |
|---|---|---|
| `Livekit:ApiKey`, `Livekit:ApiSecret` | env / user secrets | Credenziali LiveKit |
| `Livekit:InternalUrl` | env / appsettings | URL di LiveKit per il backend |
| `Livekit:PublicUrl` | env / appsettings | URL di LiveKit restituito insieme ai token |
| `Cors:AllowedOrigins` | env / appsettings | Origini accettate dal backend. Se manca, nessun browser può chiamare le API da un'altra origine |
| `Database:MigrateOnStartup` | env / appsettings | Applica le migration all'avvio. Predefinito `true` |
| `ConnectionStrings:DefaultConnection` | env / appsettings | Stringa di connessione, senza password |
| `DatabasePassword` | env / user secrets | Password di SQL Server, aggiunta alla stringa di connessione |
| `Seed:AdminEmail`, `Seed:AdminPassword` | env / user secrets | Primo amministratore. Se mancano, viene registrato un avviso e l'account non viene creato |

## 7. Visore Unity

### 7.1 Requisiti

| Elemento | Valore |
|---|---|
| Editor | Unity 6000.3.21f1 con Android Build Support, Universal Render Pipeline |
| Dispositivo | Meta Quest 3 / 3S, modalità sviluppatore attiva |
| Destinazione | Android, ARM64, API minima 32 (Android 12L) |
| SDK LiveKit | `io.livekit.livekit-sdk`, fissato al commit `356bf5dfe079fd981cd514271b32d6cfe5d5516f` |
| XR | `com.unity.xr.openxr` 1.16.1, `com.unity.xr.meta-openxr` 2.7.0 |
| Input | `com.unity.inputsystem` 1.20.0 |

Alla prima apertura Unity scarica i pacchetti, compreso l'SDK LiveKit da GitHub: servono Git e una connessione a Internet.

### 7.2 Avvio della demo

1. Aprire `Unity/Demo-Livekit` da Unity Hub e impostare Android come piattaforma.
2. Aprire la scena `Assets/Scenes/SampleScene.unity`.
3. Sull'oggetto `LobbyHost`, impostare:

   | Campo | Valore |
   |---|---|
   | `Backend Url` | `http://<IP_HOST>:5250` |
   | `Livekit Url Override` | `ws://<IP_HOST>:7880` |

4. In `.env`, impostare `NODE_IP=<IP_HOST>`: con `127.0.0.1` il visore non riceve né invia audio e video.
5. Collegare il visore via USB ed eseguire Build And Run.
6. Nel visore, concedere i permessi per la camera e il microfono.

Il visore e il computer devono essere sulla stessa rete. Il tasto A del controller destro alterna AR e VR (tasto M nell'Editor).

### 7.3 Componenti

Tutti i tipi sono nel namespace `LiveKitHost`.

| File in `Assets/LiveKitHost/` | Funzione |
|---|---|
| `Runtime/LobbyHost.cs` | Crea la stanza, si connette, pubblica audio e video |
| `Runtime/LobbyApiClient.cs` | Client HTTP per `POST /rooms` |
| `Runtime/StreamCompositor.cs` | Compone il video trasmesso e cambia modalità tra AR e VR |
| `Runtime/ArBootstrap.cs` | Permesso e immagini della camera, passthrough |
| `Prefabs/LiveKitHost.prefab` | I tre componenti già configurati |

| Modalità | Cosa vede chi indossa il visore | Video trasmesso |
|---|---|---|
| AR | Mondo reale con oggetti virtuali | Immagine della camera con gli oggetti virtuali sovrapposti |
| VR | Scena virtuale | Scena virtuale vista dalla testa |

La modalità si cambia da codice con `StreamCompositor.SetMode(HeadsetMode.AR)` o `SetMode(HeadsetMode.VR)`, senza interrompere la trasmissione.

Il video è pubblicato come condivisione schermo (`host-screen`, 1280 x 960, massimo 30 fps e 3 Mbps), perché il token host non consente la sorgente `camera`.

## 8. Integrazione in un altro progetto Unity

La cartella `Assets/LiveKitHost` è pensata per essere portata in un altro progetto. Il pacchetto si genera dal progetto dimostrativo:

- dall'Editor: `Tools > LiveKit Host > Esporta pacchetto`;
- da riga di comando, a progetto chiuso:

  ```bash
  Unity.exe -batchmode -quit -projectPath Unity/Demo-Livekit -buildTarget Android -executeMethod LiveKitHostExporter.Export
  ```

Il risultato è `Unity/Demo-Livekit/Exports/LiveKitHost.unitypackage`, escluso da Git.

Nel progetto di destinazione:

1. Aggiungere a `Packages/manifest.json` le dipendenze indicate nella sezione 2.2 della [guida di LiveKitHost](../Unity/Demo-Livekit/Assets/LiveKitHost/README.md) (in inglese).
2. Importare `LiveKitHost.unitypackage`.
3. Applicare le impostazioni di progetto della sezione 2.3 della guida.
4. Aggiungere `LiveKitHost.prefab` alla scena e impostare `Backend Url` e `Livekit Url Override`.
5. Se la camera principale non ha il tag `MainCamera`, assegnarla a `ArBootstrap > Target Camera` e a `StreamCompositor > Head Camera`.
6. Calibrare l'allineamento AR come descritto nella sezione 5.1 della guida.

Il pacchetto non include dipendenze e impostazioni di progetto: i punti 1 e 3 sono indispensabili. Il backend deve essere raggiungibile dal visore.

## 9. API REST

URL di base: `http://localhost:5250`, oppure `https://<IP_HOST>:8443` tramite Caddy. I corpi sono in JSON, con proprietà in camelCase.

| Metodo | Percorso | Autenticazione | Descrizione |
|---|---|---|---|
| POST | `/auth/login` | Nessuna | Accesso con email e password |
| POST | `/auth/refresh` | Nessuna | Rinnovo dei token |
| GET | `/auth/me` | Bearer | Utente collegato |
| GET | `/rooms` | Bearer | Stanze attive |
| POST | `/rooms` | Nessuna | Crea una stanza e restituisce il token host (visore) |
| GET | `/token?room=<nome>` | Bearer | Token LiveKit per entrare in una stanza |
| GET | `/admin/users` | Bearer, ruolo `Admin` | Elenco degli account |
| POST | `/admin/users` | Bearer, ruolo `Admin` | Crea un account |
| PUT | `/admin/users/{id}/password` | Bearer, ruolo `Admin` | Imposta una nuova password e sblocca l'account |
| DELETE | `/admin/users/{id}` | Bearer, ruolo `Admin` | Elimina un account |

### 9.1 Autenticazione

`POST /auth/login`

```json
{ "email": "operatore@example.com", "password": "********" }
```

Risposta `200 OK`, identica per `/auth/refresh`, che riceve `{ "refreshToken": "..." }`:

```json
{
  "tokenType": "Bearer",
  "accessToken": "CfDJ8...",
  "expiresIn": 3600,
  "refreshToken": "CfDJ8..."
}
```

- `accessToken` dura 1 ora e va inviato come `Authorization: Bearer <accessToken>`. È un token opaco di ASP.NET Identity, non un JWT.
- `refreshToken` dura 14 giorni.
- Dopo 5 tentativi falliti l'account resta bloccato per 5 minuti.

`GET /auth/me` restituisce:

```json
{ "email": "operatore@example.com", "name": "operatore@example.com", "isAdmin": false }
```

### 9.2 Stanze

`POST /rooms`

```json
{ "userId": "visore-01", "displayName": "Visore A" }
```

Risposta `200 OK`:

```json
{
  "roomName": "af8f807e-2720-4ab1-aab3-76245d2bc37e",
  "connection": { "token": "eyJhbGciOi...", "url": "ws://localhost:7880" }
}
```

La stanza si chiude dopo 30 secondi se nessuno entra e 180 secondi dopo l'uscita dell'ultimo partecipante.

`GET /rooms`

```json
[
  { "sid": "RM_wTJJTrYDikMH", "name": "af8f807e-2720-4ab1-aab3-76245d2bc37e", "displayName": "Visore A", "numParticipant": 1 }
]
```

`displayName` è il nome indicato alla creazione; se manca, coincide con `name`.

`GET /token?room=<nome>`

```json
{ "token": "eyJhbGciOi...", "url": "ws://localhost:7880" }
```

| Token | Può pubblicare | Identità |
|---|---|---|
| Host (visore) | Microfono e condivisione schermo | `userId` della richiesta |
| Operatore | Solo microfono | `<id utente>:<8 caratteri esadecimali>`, diversa a ogni richiesta |

Il backend non verifica che la stanza richiesta in `/token` esista.

### 9.3 Account

`POST /admin/users`

```json
{ "email": "operatore@example.com", "password": "********", "isAdmin": false }
```

La risposta `201 Created` ha lo stesso formato degli elementi di `GET /admin/users`:

```json
{ "id": "23ed5dbc-110d-4e65-8ad0-49f469c2a286", "email": "operatore@example.com", "isAdmin": false, "isLockedOut": false }
```

`PUT /admin/users/{id}/password` riceve `{ "password": "********" }` e risponde `204`. I refresh token già emessi smettono di funzionare; gli access token restano validi fino alla scadenza. `DELETE` risponde `204`; un amministratore non può eliminare il proprio account.

### 9.4 Codici di errore

| Codice | Causa |
|---|---|
| 400 | Parametro mancante, corpo non valido o password non conforme |
| 401 | Credenziali errate, account bloccato, token assente o scaduto |
| 403 | Manca il ruolo `Admin` |
| 404 | Account inesistente |
| 409 | Esiste già un account con la stessa email |
| 500 | LiveKit non raggiungibile o credenziali LiveKit errate (`/rooms`) |

## 10. Risoluzione dei problemi

| Sintomo | Causa e rimedio |
|---|---|
| `manca la password MSSQL_SA_PASSWORD` all'avvio | Il file `.env` manca o la variabile è vuota |
| Il backend non parte, SQL Server risulta `unhealthy` | `MSSQL_SA_PASSWORD` non rispetta i requisiti, oppure è cambiata dopo la creazione del volume: ripristinare il valore precedente |
| Accesso rifiutato al primo avvio | `ADMIN_PASSWORD` non conforme: l'errore è in `docker compose logs backend`. Correggere `.env` ed eseguire `docker compose up -d` |
| "Backend non raggiungibile" nella console | `VITE_API_URL` errato (dopo la modifica serve `--build`), `FRONTEND_ORIGIN` diverso dall'indirizzo aperto nel browser o certificato della porta 8443 non accettato |
| La stanza si apre, ma audio e video non arrivano | `NODE_IP` errato, oppure porte 7881/TCP e 7882/UDP bloccate dal firewall |
| Microfono non disponibile nel browser | La pagina non è su `localhost` né su HTTPS: usare il profilo `vm` |
| Il visore non crea la stanza | `Backend Url` errato, porta 5250 bloccata o visore su un'altra rete |
| Oggetti virtuali spostati rispetto al mondo reale | Allineamento AR non calibrato: sezione 5.1 della guida di LiveKitHost |

I messaggi del visore si leggono con `adb logcat -s Unity`; i prefissi sono `[LobbyHost]` e `[ArBootstrap]`.

## 11. Limiti noti

| Ambito | Limite |
|---|---|
| Autenticazione del visore | `POST /rooms` è aperto: chi raggiunge il backend può ottenere un token host. Sono previste chiavi per dispositivo; la tabella `Devices` esiste, ma non è ancora usata |
| Revoca dei token | Dopo un cambio password o l'eliminazione di un account, l'access token resta valido fino a 1 ora |
| Account | Un solo ruolo (`Admin`), nessuna disattivazione, nessun cambio password autonomo, nessun registro delle operazioni |
| Token nel browser | Salvati in `sessionStorage`, o in `localStorage` con "Ricordami": leggibili dagli script della pagina |
| Indirizzi nel codice | `192.168.1.100` compare in `Caddyfile`, `SampleScene.unity`, `LiveKitHost.prefab` e `LiveKitHostExporter.cs` |
| Allineamento AR | Gli offset della camera partono da zero e vanno misurati sul dispositivo |
| Test | Coprono solo il backend; frontend e Unity si verificano a mano |
