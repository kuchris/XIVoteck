# XIVoteck（探測版）

用來確認：FF14 發起「投票除名 / 投票放棄任務」時，客戶端到底有沒有收到發起人的資料。

## 安裝（開發者 plugin）

1. 編譯：
   ```powershell
   dotnet build C:\Users\<you>\Desktop\git\xivoteck\XIVoteck -c Debug
   ```
2. 遊戲內輸入 `/xlsettings` → **Experimental** → **Dev Plugin Locations**，加入：
   `C:\Users\<you>\Desktop\git\xivoteck\XIVoteck\bin\Debug\XIVoteck.dll`，按 + 再存檔。
3. `/xlplugins` → **Dev Tools / Installed Dev Plugins** → 啟用 **XIVoteck**。

## 目前已知

| 投票類型 | 狀態 |
|---|---|
| 投票放棄任務 | ✅ 已確認（2026-12-02，2 人隊伍）。開始投票時聊天欄會顯示「投票放棄任務的發起人：XXX」 |
| 投票踢人 | ❓ 還沒抓到樣本，探測功能持續記錄 |

解碼方式：伺服器送來一個 DirectorUpdate（ActorControl 類型 `0x6D`）：

```
param1 = 副本 director ID
param2 = 0x40000008  投票放棄開始   → param4 = 發起人 entityId
param2 = 0x40000009  投票放棄結果   → param5 = 發起人 entityId
```

plugin 是用封包內容辨識，不依賴 opcode（目前是 `0x034E`，改版會變）。

## 使用

- **發起人小視窗**：只在遊戲的「Vote Abandon」投票視窗（`VoteKickReply`）顯示時出現，投票視窗關掉就跟著消失。顯示投票類型、發起人名字 @ 伺服器、時間。發起人必須是這次投票解出來的（時間差 5 秒內），不會顯示上一次的舊名字。
- **聊天欄顯示**：投票開始時在聊天欄印出「[XIVoteck] Vote to abandon started by: 名字 @ 伺服器」（名字有顏色，而且是玩家連結：可以點或右鍵，跟聊天欄其他人名一樣能選取目標、密語、查看資訊）。設定視窗的 **Also show in chat** 可以開關，預設開啟。
- **調位置**：投票視窗開著的時候，直接拖動小視窗，放開就會記住它和投票視窗的相對位置。
- **設定視窗**：plugin 列表裡的「Open」或齒輪按鈕，或直接打 `/voteprobe`。可以開關小視窗、調位置、重設位置、開關開發者模式。
- `/voteprobe window`：啟用／停用發起人小視窗（預設啟用，會存檔）。
- `/voteprobe nudge <x> [y]`：用數字設定位置（以投票視窗**右上角**為基準，X 負數往左、Y 正數往下，預設 `-2 0`）。只打 `/voteprobe nudge` 顯示目前數值。

## 開發者模式（探測報告）

預設關閉。在設定視窗勾選 **Developer mode (probe reports)** 才會啟用，用來解新的投票類型（例如投票踢人）。

關閉時：不保留封包和事件紀錄、不自動存報告、聊天欄不會出現除錯訊息，只做發起人偵測。

開啟時：
- 偵測到投票視窗或投票相關的系統訊息時，聊天欄會出現「Vote detected, saving report in 3s...」，接著存一份報告。
- 設定視窗多出「Save report now」和「Open report folder」按鈕。
- `/voteprobe report`：手動立刻存一份。
- `/voteprobe open`：打開報告資料夾。

報告存在 `%APPDATA%\XIVLauncher\pluginConfigs\XIVoteck\reports\vote-日期-時間.txt`。
eportsote-日期-時間.txt`。

## 報告裡看什麼

- **SCAN: party IDs / names found in packets**：觸發前後 5 秒內，哪些封包含有隊員的 contentId / entityId / 名字。
  如果某個封包同時含有「被投的人」和「另一個不是你的隊員」，那個隊員很可能就是發起人。
- **Opcodes seen within ±5s that did NOT appear before**：只在投票時出現的封包類型，最可能是投票封包。
- **Events** 裡的 `[director]` 行：所有 `0x400000xx` 的 DirectorUpdate，若參數是隊員會標出名字（投票踢人主要看這個）。
- `[log]` 行的 `source=` 不可靠：放棄投票的結果訊息顯示的是你自己，不是發起人。

注意：報告含有隊員名字和 ID，公開分享前請先遮掉。

## 注意事項

- 一次報告後 30 秒內不會再自動觸發（手動 `/voteprobe report` 不受限）。
- 你自己發起的投票也會被記錄（`up` 方向的封包），可以用來對照封包格式。
