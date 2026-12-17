# 猜名字

多人連線的猜名字派對遊戲。每個人頭上都貼著一個人名，大家都看得到，只有你自己看不到。輪流問是非題，猜出自己是誰。

## 遊戲規則

1. 一位玩家建立房間，其他人輸入 4 位數字的房號加入（2 到 10 人），由房主開始遊戲。
2. 每個人寫下一個人名，系統隨機分配，不會有人抽到自己出的題目。
3. 輪到你時，選擇一種行動：
   - **提問**：問一個是非題，由其他所有玩家回答「是」或「不是」。
   - **猜名字**：猜中就完成遊戲，猜錯則換下一位。不分大小寫，並忽略前後空白。
   房主可以在開始前設定時限，預設都是不限時：
   - **行動**（30、60、90 秒）：時間內沒有提問或猜名字，就換下一位。
   - **投票**（15、30、60 秒）：時間到就以已收到的回答結算，沒回答的人視為棄權。
4. 依猜中順序排名次。只剩一人還沒猜中時該局結束，公開所有題目。

斷線後 30 秒內回來（包含重新整理頁面）可以繼續玩，超過就會被移出房間。

## 開始使用

需要 [.NET 10 SDK](https://dotnet.microsoft.com/download) 和 [Node.js](https://nodejs.org/) 22.12 以上。

啟動後端（<http://localhost:5080>）：

```bash
cd Server
dotnet run
```

另開一個終端機啟動前端：

```bash
cd client
npm install
npm run dev
```

打開 <http://localhost:5173> 就能玩。想自己測試多人遊戲，可以開多個分頁，每個分頁都是不同的玩家。

要讓同一個區域網路的人加入，改用 `npm run dev -- --host` 啟動前端，再把畫面上顯示的 Network 網址分享給他們。

## 使用 Docker

只想玩的話，不需要下載原始碼，一行指令就能啟動：

```bash
docker run --rm -p 8080:8080 ghcr.io/l-law1iet/guess-name
```

打開 <http://localhost:8080> 就能玩，同一個區域網路的人則使用 `http://<你的 IP>:8080`。支援 amd64 與 arm64。

- 更新到最新版：`docker pull ghcr.io/l-law1iet/guess-name`
- 固定版本：在名稱後面加上版本號，例如 `:1.1.0`、`:1.1` 或 `:1`
- 覆寫遊戲設定：使用環境變數，例如 `-e Game__MaxPlayers=6`

從原始碼自行建置：

```bash
docker build -t guess-name .
docker run --rm -p 8080:8080 guess-name
```

## 專案結構

| 路徑 | 內容 |
| --- | --- |
| `Server/Contracts/` | DTO 與 `IGameClient`，前後端溝通格式的單一事實來源 |
| `Server/Game/` | 房間管理、錯排分配與遊戲規則 |
| `Server/Hubs/` | SignalR Hub、狀態推播與斷線清理 |
| `Server.Tests/` | xUnit 單元測試與 SignalR 整合測試 |
| `client/` | Vite + React + TypeScript 前端 |

### 設計重點

- **不會洩漏答案**：後端替每位玩家各自產生狀態。在你猜中或該局結束前，你的題目不會出現在送給你的封包裡，打開開發者工具也看不到。
- **前後端型別同步**：修改 `Server/Contracts/` 後，必須一併更新 `client/src/types/contracts.ts`。

## 設定

可以在 `Server/appsettings.json` 加入 `Game` 與 `RateLimit` 區段來覆寫預設值：

```json
{
  "Game": {
    "MaxPlayers": 10,
    "MaxRooms": 20,
    "RoomIdleTimeout": "00:30:00",
    "DisconnectGracePeriod": "00:00:30"
  },
  "RateLimit": {
    "RoomCreationsPerMinute": 5,
    "ConnectionsPerMinute": 60
  }
}
```

所有選項請見 [`GameOptions.cs`](Server/Game/GameOptions.cs) 與 [`RateLimitOptions.cs`](Server/RateLimiting/RateLimitOptions.cs)。文字長度上限在前端也有一份，修改時要一起調整。

### 流量限制

| 限制 | 預設值 |
| --- | --- |
| 同時存在的房間 | 20 間 |
| 沒有玩家操作的房間 | 30 分鐘後自動關閉 |
| 單一 IP 建立房間 | 每分鐘 5 次，同時最多 3 間 |
| 單一 IP 輸入不存在的房號 | 每 10 分鐘 10 次，超過後暫時不能加入任何房間 |
| 單一 IP 建立連線 | 每分鐘 60 次 |
| 暱稱／題目／問題長度 | 12／30／50 字 |

**放在反向代理後面時，必須設定環境變數 `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true`**，並由代理設定 `X-Forwarded-For`。否則所有玩家看起來都來自代理的 IP，會共用同一份額度，也會一起被鎖住。反過來，直接對外公開時不要啟用，否則任何人都能偽造 IP 來繞過限制。

## 開發

提交前請確認以下指令全數通過：

```bash
dotnet build
dotnet test
cd client && npx tsc --noEmit
```

### 發佈

推送到 `main` 後，GitHub Actions 會先執行測試，通過後由 [semantic-release](https://semantic-release.gitbook.io/) 依 commit message 自動產生版本號、tag 與 [GitHub Release](https://github.com/L-Law1iet/GuessName/releases)，並將 image 推送到 GitHub Container Registry。Commit message 的格式請見 [`CLAUDE.md`](CLAUDE.md)。

## 目前的限制

- 房間只存在記憶體中，後端重新啟動後，進行中的遊戲會消失。
- 只能執行單一執行個體。房間不會在多個容器之間共享，同房玩家若連到不同容器就無法一起玩。
- 應用程式本身只提供 HTTP。公開到網際網路時，請在前面放置處理 HTTPS 的反向代理，並允許 `/gamehub` 的 WebSocket 連線。

## 授權

本專案採用 [MIT 授權](LICENSE)。
