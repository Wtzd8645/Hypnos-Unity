# Foundation 日誌寫入入口設計準則

本準則適用於 Hypnos（C#）Foundation 的日誌寫入入口。日誌的篩選、格式與保存由 Logging 模組負責，見 [Logging 設計準則](../logging/criteria.md)。[Foundation 設計準則](criteria.md)的全部要求也適用於本功能。

## Goals

### G1 各層都能寫入

可依賴 Unity 的程式，不論位於哪一層，都能以相同方式從任何執行緒寫入日誌。

### G2 分類由遊戲定義

入口不依賴特定遊戲的[分類](../../glossary/logging.md#log-category)，每個遊戲能定義自己的分類。

### G3 標明用途

寫入日誌的程式能標明每筆日誌是 [Record](../../glossary/logging.md#record) 或 [Debug](../../glossary/logging.md#debug)。

### G4 分級

日誌以等級區分從執行細節到明確失敗的程度。任何建置都不得移除某個等級的日誌。

### G5 不影響寫入的程式

接收日誌的程式失敗時，不得中斷寫入日誌的程式。沒有程式接收日誌，或接收失敗時，Info 以上的日誌仍須出現在 Unity Console。

### G6 不輸出也不保存的日誌不組出內容

寫入日誌的程式必須能讓既不輸出也不保存的日誌不組出主題、內容與欄位。這樣的寫入不得配置記憶體。

### G7 從 Console 找到寫入位置

在 Unity 編輯器的 Console 開啟一筆日誌時，開啟的是寫入該日誌的程式位置，不是 Logging 自己的程式。
