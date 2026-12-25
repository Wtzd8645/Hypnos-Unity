# Logging 設計準則

本準則適用於 Hypnos Logging（C#），包含 Foundation 的寫入入口，以及負責篩選、格式與保存的模組。

## Goals

### G1 跨專案使用

不同 Unity 專案能共用 Logging，無須依賴特定遊戲的[分類](../../glossary/logging.md#log-category)。

### G2 各層都能寫入

可依賴 Unity 的程式，不論位於哪一層，都能以相同方式從任何執行緒寫入日誌。

### G3 不影響寫入的程式

輸出或保存失敗不得中斷寫入日誌的程式。沒有啟動保存或保存失敗時，未被篩選掉的 Info 以上日誌仍須出現在 Unity Console。

### G4 區分用途

未被篩選掉的 [Record](../../glossary/logging.md#record) 都列入保存，[Debug](../../glossary/logging.md#debug) 只在[診斷模式](../../glossary/logging.md#diagnostic-mode)下保存。診斷模式可在執行中切換。

### G5 分級與篩選

日誌可依等級與[分類](../../glossary/logging.md#log-category)篩選。篩選不得隱藏 Error。

### G6 格式一致

從保存的日誌能辨認時間、等級、主題、內容與欄位。日誌內容不得使一筆日誌被讀成多筆，或被讀出不存在的欄位。

### G7 可追溯執行環境

從保存的日誌能辨認每次執行的開始時間、App 版本與裝置環境。

### G8 保存關鍵日誌

Warning 與 Error 必須及早保存，不等到程式關閉。程式正常關閉、因未處理的例外終止，或更換日誌檔案時，先前列入保存的日誌必須完整保留。

### G9 控制本機容量

日誌檔案的總容量不得超過上限，但多個程式同時執行時可以暫時超過。超過時從最早的日誌檔案開始刪除，不得刪除其他檔案。

### G10 相容範圍

Logging 相容於 Unity 2021.3 以上版本、.NET Standard 2.1 與 IL2CPP，支援 Standalone 與 Android ARM64。

## Non-goals

- 保留作業系統強制終止或原生程式崩潰前尚未保存的日誌。
- 遮蔽日誌內容中的敏感資料。
- 上傳日誌。
