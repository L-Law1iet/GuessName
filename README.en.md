# Guess Name

[繁體中文](README.md) | **English**

A multiplayer "Who am I?" party game for the browser. Everyone has a name stuck to their forehead that all the other players can see. Take turns asking yes-or-no questions and work out who you are.

> The game interface is currently available in Traditional Chinese only.

## How to play

1. One player creates a room and the others join with its 4-digit code (2 to 10 players). The host starts the game.
2. Everyone writes down a person's name. The names are dealt out at random, and nobody gets the one they wrote.
3. On your turn, choose one action:
   - **Ask** a yes-or-no question. Every other player answers "yes", "no" or "don't understand".
   - **Guess** your name. A correct guess finishes your game; a wrong one passes the turn. Letter case, spaces and punctuation are ignored, so "Albert Einstein" and "albert-einstein" both count.

   The host can set time limits before the game starts. Both are off by default:
   - **Turn** (30, 60 or 90 seconds): if you neither ask nor guess in time, your turn is skipped.
   - **Vote** (15, 30 or 60 seconds): when time runs out, the answers received so far are counted and everyone else abstains.
4. Players are ranked in the order they guess correctly. The round ends when only one player is left, and all names are revealed.

If you lose your connection or refresh the page, you have 60 seconds to come back before you are removed from the room.

## Run with Docker

If you just want to play, one command is enough. There is no need to download the source code:

```bash
docker run --rm -p 8080:8080 ghcr.io/l-law1iet/guess-name
```

Open <http://localhost:8080> to play. Others on the same network can use `http://<your IP>:8080`. Images are available for amd64 and arm64.

- Update to the latest version: `docker pull ghcr.io/l-law1iet/guess-name`
- Pin a version: add a tag such as `:1.1.0`, `:1.1` or `:1`
- Override game settings: use environment variables, for example `-e Game__MaxPlayers=6`

To build the image from source:

```bash
docker build -t guess-name .
docker run --rm -p 8080:8080 guess-name
```

## Run from source

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download) and [Node.js](https://nodejs.org/) 22.12 or later.

Start the server (<http://localhost:5080>):

```bash
cd Server
dotnet run
```

Start the client in another terminal:

```bash
cd client
npm install
npm run dev
```

Open <http://localhost:5173> to play. To try a multiplayer game on your own, open several tabs: each tab is a separate player.

To let others on your network join, start the client with `npm run dev -- --host` and share the Network URL it prints.

## Share it online with Tailscale Funnel

[Tailscale Funnel](https://tailscale.com/kb/1223/funnel) puts the game running on your computer on the internet and takes care of HTTPS. You don't need a static IP or any router setup, and your friends don't need to install Tailscale.

1. Start the game so that it only accepts local connections:

   ```bash
   docker run -d --name guess-name --restart unless-stopped \
     -p 127.0.0.1:8080:8080 \
     -e ASPNETCORE_FORWARDEDHEADERS_ENABLED=true \
     ghcr.io/l-law1iet/guess-name
   ```

2. Turn on Funnel (you may need `sudo` on Linux). The first time, follow the link it prints to enable the feature:

   ```bash
   tailscale funnel --bg 8080
   ```

3. Run `tailscale funnel status` to find the `https://` URL, then share it. Players on your own network use the same URL.

Both of these settings in step 1 are required:

- `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true` lets the game see each visitor's real IP address. Without it, all players appear to share one IP address and therefore one set of [rate limits](#rate-limits).
- `-p 127.0.0.1:8080:8080` only accepts traffic forwarded by Tailscale on the same machine. With `-p 8080:8080`, people on your network could bypass Tailscale and fake their IP address to get around the limits.

To update, run the commands below and then repeat step 1. Games in progress will be lost. Funnel does not need to be set up again:

```bash
docker pull ghcr.io/l-law1iet/guess-name
docker rm -f guess-name
```

To stop sharing: `tailscale funnel --https=443 off`

## Configuration

To override the defaults, add `Game` and `RateLimit` sections to `Server/appsettings.json`:

```json
{
  "Game": {
    "MaxPlayers": 10,
    "MaxRooms": 20,
    "RoomIdleTimeout": "00:30:00",
    "DisconnectGracePeriod": "00:01:00"
  },
  "RateLimit": {
    "RoomCreationsPerMinute": 5,
    "ConnectionsPerMinute": 60
  }
}
```

See [`GameOptions.cs`](Server/Game/GameOptions.cs) and [`RateLimitOptions.cs`](Server/RateLimiting/RateLimitOptions.cs) for every option. The client has its own copy of the text length limits, so change both together.

### Rate limits

| Limit | Default |
| --- | --- |
| Rooms open at once | 20 |
| Rooms with no player activity | Closed after 30 minutes |
| Rooms created per IP address | 5 per minute, 3 open at once |
| Non-existent room codes entered per IP address | 10 per 10 minutes, then joining any room is blocked for a while |
| Connections per IP address | 60 per minute |
| Nickname / name / question length | 12 / 30 / 50 characters |

**Behind a reverse proxy, you must set the environment variable `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true`** and have the proxy set `X-Forwarded-For`. Otherwise every player appears to come from the proxy's IP address, so they all share the same limits and get locked out together. Do not enable it when the game is exposed directly, because anyone could then fake their IP address to get around the limits.

## Project structure

| Path | Contents |
| --- | --- |
| `Server/Contracts/` | DTOs and `IGameClient`, the single source of truth for client-server messages |
| `Server/Game/` | Room management, name assignment and game rules |
| `Server/Hubs/` | SignalR hub, state updates, time limits and room cleanup |
| `Server/RateLimiting/` | Per-IP rate limits |
| `Server.Tests/` | xUnit unit tests and SignalR integration tests |
| `client/` | Vite + React + TypeScript client |

### Design notes

- **Answers never leak.** The server builds a separate state for each player. Until you guess correctly or the round ends, your own name is never sent to you, so it cannot be found in the browser's developer tools.
- **Shared types.** After changing `Server/Contracts/`, update `client/src/types/contracts.ts` to match.

## Development

Make sure all of these pass before committing:

```bash
dotnet build
dotnet test
cd client && npx tsc --noEmit
```

### Releases

Every push to `main` runs the tests in GitHub Actions. If they pass, [semantic-release](https://semantic-release.gitbook.io/) uses the commit messages to create the version number, tag and [GitHub Release](https://github.com/L-Law1iet/GuessName/releases), and the image is pushed to GitHub Container Registry. The commit message format is described in [`CLAUDE.md`](CLAUDE.md) (in Chinese).

## Limitations

- Rooms are kept in memory, so restarting the server ends any games in progress.
- Only a single instance is supported. Rooms are not shared between containers, so players connected to different ones cannot play together.
- The app itself only serves HTTP. To put it on the internet, use a reverse proxy that handles HTTPS and allows WebSocket connections to `/gamehub`.

## License

Released under the [MIT License](LICENSE).
