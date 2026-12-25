# Flow 設計準則

本準則適用於 Hypnos Flow 模組（C#）。

## Goals

### G1 跨專案使用

不同 Unity 專案能共用本模組，無須依賴特定遊戲的[流程狀態](../../glossary/flow.md#flow-state)。

### G2 階層狀態

子狀態可共用父狀態的資源與[轉換](../../glossary/flow.md#transition)。

### G3 規則明確

[流程](../../glossary/flow.md#flow)只依使用端宣告的規則切換，宣告錯誤在流程開始前就能發現。

### G4 非同步進出

流程狀態的進入與離開可跨多個影格，且切換不會重疊。

### G5 訊號不遺失

切換期間收到的[訊號](../../glossary/flow.md#signal)，在切換完成後仍會處理。

### G6 失敗可復原

進入或離開流程狀態時發生未預期的例外後，流程可前往使用端指定的狀態，使用端也能得知原因。

### G7 隨時可結束

使用端在任何時刻都能同步結束流程，並釋放所有流程狀態。

### G8 相容範圍

模組相容於 Unity 2021.3 以上版本、.NET Standard 2.1 與 IL2CPP，支援 Standalone 與 Android ARM64。

## Non-goals

- AI 與角色動作的狀態機。
- 保存或還原流程所在的位置。
- 載入場景或 UI。
