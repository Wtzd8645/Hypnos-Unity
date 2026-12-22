# Network 設計準則

本準則適用於 Hypnos Network 模組（C#）。

## Goals

- **G1 跨專案使用**　不同 C# 專案能共用本模組，無須依賴特定遊戲或後端服務。
- **G2 自訂封包與訊息格式**　使用端可定義封包邊界、封包格式與訊息格式，並提供 [Codec](../../glossary/network.md#codec) 及訊息配置方式。透過自訂格式，TCP 通訊器須能與 Hypnos 伺服器網路模組互通。
- **G3 Client 與 Server 共存**　使用端可單獨運行 Client 或 Server，也可在同一程序內同時運行兩種角色。
- **G4 通訊器管理**　模組統一管理[通訊器](../../glossary/network.md#communicator)的生命週期。各通訊器自行管理其底層連線。
- **G5 通訊器操作**　使用端可取得具體型別的通訊器，透過該型別提供的介面執行適合其通訊協定與角色的操作。
- **G6 背景通訊與結果交付**　底層通訊在背景持續運作，無須等待使用端呼叫 `Update`。模組只在 `Update` 執行期間，由呼叫 `Update` 的執行緒交付收到的資料、連線事件，以及非同步操作的結果與錯誤。
- **G7 資源上限與耗盡策略**　每個通訊器的資源用量都有明確上限。使用端可為各通訊器獨立設定上限與資源耗盡時的處理策略。對 Server 通訊器，使用端還可為個別連線設定上限與策略。每條連線的用量也計入所屬通訊器的總量。
- **G8 支援的資料層級**　模組支援 Stream、Packet 與 Message 三種[資料層級](../../glossary/network.md#data-level)的收送。
- **G9 自訂通訊器**　使用端無須修改模組原始碼，即可透過公開的擴充契約實作及整合自訂通訊器。自訂通訊器與內建通訊器共用生命週期管理及結果交付機制。

## Non-goals

- 遊戲邏輯、認證、Session 編排、應用層的重連策略與心跳機制。
- 解讀訊息的語意或依訊息 ID 分派。
- 補平不同[傳輸](../../glossary/network.md#transport)的語意差異，例如為 UDP 提供送達保證或以 HTTP 模擬伺服器推送。

## Fixed Constraints

- 模組原始碼不引用 Unity 組件，也不使用內部依賴 Unity 的 Hypnos 元件。
- 模組須相容於 Unity 的 .NET Standard 2.1 與 IL2CPP，支援 Standalone 與 Android ARM64。
