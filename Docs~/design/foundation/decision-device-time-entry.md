# 裝置時間的讀取入口在 Foundation，Chrono 不提供來源

Hypnos（C#）將[裝置時間](../../glossary/chrono.md#device-time)的讀取入口與來源介面放在 Foundation，沒有接上來源時回傳系統時間。Chrono 模組不提供來源。這項決定適用於所有讀取裝置時間的程式，依據[裝置時間設計準則](criteria-device-time.md)中的讀取裝置時間（G1）與測試可控（G2）需求。

Hypnos 的模組之間不能互相依賴，因此裝置時間若由 Chrono 提供，Local Storage 等其他模組就無法讀取。讀取系統時間只是標準函式庫功能的包裝，不屬於單一技術領域，適合放在 Foundation。入口放在 Foundation 後，引用 Foundation 的各層都以相同方式讀取。這與[日誌的寫入入口](../logging/decision-layer-division.md)採相同的劃分。

Chrono 沒有要加在系統時間之上的行為，所以不接上來源。入口保留來源介面，只供測試替換讀到的時間。校正過的時間屬於[遠端時間](../../glossary/chrono.md#remote-time)，不經由這個入口提供。

## Rejected Alternatives

- **由建立者把時間來源傳入每個需要的模組**：每個讀取裝置時間的型別都要多一個依賴，並由遊戲入口逐一接線。
- **由 Chrono 接上與系統時間相同的來源**：多出接上與解除的生命週期，讀到的時間卻沒有差別。

## Consequences

- 入口是全域狀態，同一時間只能接上一個來源。暫時替換來源的程式必須在結束時還原。
- 入口位於引用 Unity 的 Foundation 組件，因此準則禁止引用 Unity 的 Network 模組無法使用它。
