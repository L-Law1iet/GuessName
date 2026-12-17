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
5. **結束條件**：當場上只剩下 1 位玩家尚未猜中時，該局立刻結束並切換至 `RoundOver`（結算）狀態，公開所有人的題目與最終名次。

## 架構規範與驗證
- C# 的 `Server/Contracts/` 為單一事實來源（Single Source of Truth）。只要修改了 C# DTO，必須同步更新前端的 `client/src/types/contracts.ts`（屬性命名統一採 `camelCase`）。
- 每次完成任何開發或修改任務前，**務必**依序執行以下指令並確認全數通過：
  1. `dotnet build`
  2. `dotnet test`
  3. `cd client && npx tsc --noEmit`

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
