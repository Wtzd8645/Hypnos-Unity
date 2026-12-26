# TCP 封包在背景拆解，訊息在呼叫 `Update` 的執行緒解碼

Hypnos Network（C#）的 TCP Client 與 Server 在 Message [資料層級](../../glossary/network.md#data-level)接收資料時，由背景執行緒透過 Frame Codec 拆解並驗證封包。呼叫 `Update` 的執行緒透過 Message Codec 解碼訊息，接收訊息物件的配置與回收也在同一執行緒上完成。

[設計準則](criteria.md)要求背景通訊能在兩次 `Update` 之間持續進行（G6），並允許使用端自訂 [Codec](../../glossary/network.md#codec) 與訊息配置方式（G2）。一次 TCP 接收可能取得多個完整封包及下一個封包的開頭。在背景辨識封包邊界，模組就能先分出完整封包，繼續接收剩餘資料，等到交付時再建立訊息物件。

將訊息處理集中在呼叫執行緒，使用端就能在同一執行緒上使用 Message Codec 與物件池。

## Rejected Alternatives

- **在背景一併解碼**：雖然能減少 `Update` 的工作量，卻可能讓背景解碼與呼叫執行緒上的編碼同時使用同一個 Message Codec。使用端若採用物件池，也必須處理在背景取得物件、在呼叫執行緒歸還物件的跨執行緒存取。

## Consequences

- Frame Codec 仍須支援發送時的封包組裝與背景拆解並行。
- 模組須在交付前保留封包內容與中繼資料。
- 解碼與物件管理的成本會計入 `Update` 的執行時間。
