# 多人猜名字遊戲（Multiplayer Name Guessing Game）

## 技術棧
- 後端：ASP.NET Core (.NET 10) 搭配 SignalR（`Server/`）
- 測試：xUnit + WebApplicationFactory（`Server.Tests/`）
- 前端：Vite + React + TypeScript + `@microsoft/signalr`（`client/`）

## 遊戲規則
1. **建立與加入房間**：玩家輸入 4 碼房號加入房間，由房主按下開始遊戲，進入 `Submitting`（出題）階段。
2. **出題與分配**：每位玩家輸入 1 個人名。當所有人都送出後，後端使用錯排演算法（Derangement）隨機分配名字，確保沒有人會抽到自己出的題目，接著進入 `Playing`（遊玩）階段。
3. **資訊隱藏（極重要）**：後端必須針對每位玩家推播客製化的 `RoomStateDto`。玩家可以看見其他所有人的題目，但在自己猜中或該局結束前，自己的題目欄位必須為 `null`（嚴禁透過網路封包外洩）。
4. **回合行動**：輪到當前行動玩家（自動跳過已猜中完成遊戲的玩家）時，可二選一：
   - **提問（Ask）**：送出一個是非題。其他所有玩家（包含已完成遊戲者）針對該問題投票選擇「是」或「不是」。待所有人都投票完畢後，顯示統計結果並輪到下一位玩家。
   - **猜名字（Guess）**：送出猜測的人名（比對時須去除前後空白且不分大小寫）。
     - 猜對：該玩家標記為 `Finished`（已完成），並依猜中順序排名最終名次。
     - 猜錯：直接輪到下一位玩家。
   - **行動時限**：房主可在開始前選擇 30、60、90 秒或不限時（預設）。時限內沒有提問或猜名字，後端會自動跳到下一位玩家；問題送出後停止計時，等待投票不計入。
   - **投票時限**：房主可在開始前選擇 15、30、60 秒或不限時（預設）。時間到就以已收到的票結算，未回答者視為棄權，並輪到下一位玩家。
5. **結束條件**：當場上只剩下 1 位玩家尚未猜中時，該局立刻結束並切換至 `RoundOver`（結算）狀態，公開所有人的題目與最終名次。

## 架構規範與驗證
- C# 的 `Server/Contracts/` 為單一事實來源（Single Source of Truth）。只要修改了 C# DTO，必須同步更新前端的 `client/src/types/contracts.ts`（屬性命名統一採 `camelCase`）。
- 每次完成任何開發或修改任務前，**務必**依序執行以下指令並確認全數通過：
  1. `dotnet build`
  2. `dotnet test`
  3. `cd client && npx tsc --noEmit`

## 安全與流量限制
- 同時最多 20 個房間；30 分鐘沒有玩家操作的房間會自動關閉，並以 `RoomClosed` 通知在場玩家。
- 所有玩家輸入的文字都必須在後端檢查長度：暱稱 12 字、題目 30 字、問題 50 字。前端的 `maxLength` 與錯誤訊息要同步。
- 單一 IP 同時最多擁有 3 個房間；10 分鐘內輸入 10 次不存在的房號後，暫時不能加入任何房間。
- 任何 Hub 方法都不可透露某個房號是否存在，除非受到 `RoomCodeGuard` 保護。`RejoinRoom` 因此將「房間不存在」與「憑證錯誤」都回傳 `SessionNotFound`。
- 單一 IP 每分鐘最多建立 5 個房間、60 條連線。`AddRateLimiter` 只看得到 HTTP 請求，Hub 方法在 WebSocket 內呼叫，必須在 Hub 中另外檢查（見 `Server/RateLimiting/`）。

## Commit message 規則
所有 commit message 都必須符合 semantic-release 預設的 Angular 格式，因為版本號會依此自動產生：

```
<type>(<scope>): <說明>
```

- `scope` 可省略，說明使用繁體中文。
- `type` 決定推送到 `main` 後如何發佈：
  - `feat`：新功能，升次版本（1.**1**.0）。
  - `fix`、`perf`：修正錯誤或改善效能，升修訂版（1.0.**1**）。
  - `docs`、`test`、`refactor`、`style`、`build`、`ci`、`chore`：不發佈新版本。
- 不相容的變更必須在頁尾加上 `BREAKING CHANGE: <說明>`，升主版本（**2**.0.0）。不要只用 `feat!:`，預設設定不會辨識。
- 一個 commit 只做一類變更，不相關的修改要分開提交。
- 不要手動建立版本 tag 或修改版本號。
