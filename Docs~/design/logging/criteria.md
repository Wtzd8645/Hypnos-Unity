# Logging 設計準則

Logging 讓開發者能即時觀察程式的運行，並在問題發生後，從保存的日誌追查原因。本準則適用於 Hypnos Logging 模組（C#），它負責日誌的篩選、格式與保存。寫入日誌的入口屬於 Foundation，其要求見[日誌寫入入口設計準則](../foundation/criteria-logging-entry.md)。

## Goals

### G1 跨專案使用

不同 Unity 專案能共用本模組，無須依賴特定遊戲的[分類](../../glossary/logging.md#log-category)。

### G2 篩選

日誌可依等級與[分類](../../glossary/logging.md#log-category)篩選。篩選條件必須能在執行中改變。篩選不得隱藏 Error。

### G3 依用途保存

未被篩選掉的 [Record](../../glossary/logging.md#record) 都列入保存，[Debug](../../glossary/logging.md#debug) 只在[診斷模式](../../glossary/logging.md#diagnostic-mode)下保存。診斷模式可在執行中切換。

### G4 保存失敗仍可觀察

保存失敗時，未被篩選掉的 Info 以上日誌仍須出現在 Unity Console。

### G5 格式一致

保存的日誌使用一致的格式，能辨認時間、等級、主題、內容與欄位。日誌內容不得使一筆日誌被讀成多筆，或被讀出不存在的欄位。

### G6 可追溯執行環境

從保存的日誌能辨認每次執行的開始時間、App 版本與裝置環境。

### G7 保存關鍵日誌

Warning 與 Error 必須及早保存，不等到程式關閉。未處理的例外與 Unity 輸出的錯誤也必須保存。程式正常關閉、因未處理的例外終止，或更換日誌檔案時，先前列入保存的日誌必須完整保留，依 G8 刪除的檔案除外。

### G8 控制本機容量

日誌檔案的總容量不得超過上限，但多個程式同時執行時可以暫時超過。超過時從最早的日誌檔案開始刪除，不得刪除其他檔案。

### G9 同時執行

同一裝置上同時執行的多個程式都能各自保存日誌。

### G10 相容範圍

本模組相容於 Unity 6.7 以上版本、.NET Standard 2.1 與 IL2CPP，支援 Standalone 與 Android ARM64。

## Non-goals

- 保留作業系統強制終止或原生程式崩潰前尚未保存的日誌。
- 遮蔽日誌內容中的敏感資料。
- 上傳日誌。
- 在 macOS 與 Linux 上，防止其他程式整理容量時刪除正在寫入的日誌檔案。
