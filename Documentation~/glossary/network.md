# Network

通訊器、連線識別、傳輸、資料收送、編解碼與封包中繼資料。

<a id="communicator"></a>

**通訊器 (Communicator)**　由網路模組管理，提供具體通訊能力的獨立運作單位。一個通訊器可以管理零條、一條或多條連線。

<a id="communicator-type"></a>

**通訊器型別 (Communicator Type)**　決定[通訊器](#communicator)所採用的通訊協定、通訊角色及[資料層級](#data-level)的具體型別。

**連線控制代碼 (Connection Handle)**　由 Server 發給使用端，用於識別及操作某一次特定連線的識別值。連線結束後失效。

<a id="data-level"></a>

**資料層級 (Data Level)**　使用端與[通訊器](#communicator)交換資料時所採用的抽象層級。Stream 收送原始位元組串流，Packet 收送完整封包，Message 收送訊息物件。

<a id="transport"></a>

**傳輸 (Transport)**　[通訊器](#communicator)在網路上收送資料的方式，例如 TCP、UDP、HTTP。

<a id="codec"></a>

**Codec**　由使用端提供的編解碼元件。Frame Codec 負責組裝、拆解及驗證封包，Message Codec 負責在訊息物件與封包內容（Payload）之間轉換。

**封包中繼資料 (Frame Metadata)**　由使用端定義，隨單一封包在封包編解碼與訊息編解碼之間傳遞的附加資訊。
