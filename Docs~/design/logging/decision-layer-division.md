# 日誌的寫入入口在 Foundation，實作在 Module

Hypnos Logging（C#）將寫入入口、等級與接收介面放在 Foundation，篩選、格式、保存與生命週期則由 Module 實作。這項決定適用於 Logging 與所有寫入日誌的程式，依據[日誌寫入入口設計準則](../foundation/criteria-logging-entry.md)中的各層都能寫入（G1）與不影響寫入的程式（G5）需求。

Hypnos 的模組之間不能互相依賴，因此 Logging 若完整放在 Module，其他模組就無法寫入日誌。保存日誌又是單一技術領域的能力，不屬於只放通用型別與函式的 Foundation。

分開後，各層都能直接呼叫入口。遊戲入口在啟動時接上 Module，結束時解除。沒有接上時，入口將 Info 以上的日誌直接輸出到 Unity Console，因此不使用保存能力的專案也不會遺失錯誤。

## Rejected Alternatives

- **全部放在 Foundation**：各層都能寫入，但 Foundation 會包含檔案格式、保存與生命週期等單一技術領域的實作。
- **全部放在 Module，由使用端注入寫入介面**：每個寫入日誌的型別都要多一個依賴，並由遊戲入口逐一接線。

## Consequences

- 入口是全域狀態，同一時間只能接上一個接收者。暫時替換接收者的程式必須在結束時還原。
- 沒有接上 Module 時，日誌不會保存，也不套用篩選設定。
- 入口會輸出到 Unity Console，因此不得依賴 Unity 的 Network 與 Chrono 模組無法使用它。
