# 實作規格｜寫入前查詢

| 項目 | 內容 |
|---|---|
| 狀態 | 方案已確認（2026-12-28），尚未實作。 |
| 系統與範圍 | Hypnos Logging（C#）：Foundation 的寫入入口與接收介面（`Source/Runtime/Foundation/Logging/`），以及 Module 的 `LogManager`（`Source/Runtime/Modules/Logging/`）。 |
| 負責人 | 需求與範圍由 Neo 決定。 |
| 適用版本 | Hypnos `develop`（`6029e29` 之後）；Unity 6000.7。 |
| 需求基線 | [Logging 設計準則](../../Docs~/design/logging/criteria.md)。 |
| 相關決策 | [寫入前先查詢，不輸出也不保存的日誌不組出內容](../../Docs~/design/logging/decision-unneeded-log-cost.md)；[日誌的寫入入口在 Foundation，實作在 Module](../../Docs~/design/logging/decision-layer-division.md)。 |

## Context

現況：寫入日誌的程式呼叫入口時，必須先組好主題、內容與欄位。入口建立一筆日誌交給接收者，`LogManager` 收到後才依最低等級與[分類](../../Docs~/glossary/logging.md#log-category)篩選。入口沒有辦法讓寫入日誌的程式事先知道這筆日誌會不會被篩選掉。

問題：遊戲會在每影格執行的程式中寫入 Trace。被篩選掉的每一筆仍要組出字串、建立欄位並配置記憶體。

目的：讓寫入日誌的程式能在組出內容之前查詢，使既不輸出也不保存的日誌不組出內容、不配置記憶體，同時任何建置仍能在執行中開啟任何等級。

涵蓋：

- 入口的查詢，以及以查詢的結果寫入。
- 接收介面的查詢。
- `LogManager` 對查詢的回答。
- 上述行為的測試，以及因接收介面改變而必須修改的測試替身。

不含：

- 改寫既有的呼叫點。Hypnos 自己的呼叫點都是 Warning 與 Error 的直接寫入，維持不變。
- 降低直接寫入的成本。
- 各等級的捷徑方法（例如 `Logging.Trace`）與綁定分類的寫入物件。
- 使用端專案的修改（見 Handoff）。
- G11 所列平台的調整。

## Criteria

- Logging 設計準則 G2（各層都能寫入）、G3（不影響寫入的程式）、G4（區分用途）、G5（分級與篩選）、G11（相容範圍）與 G12（不輸出也不保存的日誌不組出內容）。
- 限制（出處：本版本庫採用的工程標準）：
  - Foundation 不得依賴 Module。
  - 正式程式的介面不得只為測試而存在。
  - 預期內的失敗以回傳值表示；`try`/`catch` 只用在負責阻止例外越過指定邊界的程式。
  - 每個 NUnit 測試類別必須以 `Category` 宣告恰好一種測試類型。
  - 行為測試必須以它陳述的行為命名。

表格｜目標與規則的對照

| 目標 | 規則 |
|---|---|
| G2 各層都能寫入 | C1.5、C2.3 |
| G3 不影響寫入的程式 | C1.6、C2.1 |
| G4 區分用途 | C4.1 |
| G5 分級與篩選 | C1.3、C4.1、C4.2 |
| G11 相容範圍 | 全部規則（證據限制見 V3） |
| G12 不輸出也不保存的日誌不組出內容 | C1.1、C1.4、C2.2、C4.3 |

## Decisions

主要方向與被否決的替代方案記錄在[決策](../../Docs~/design/logging/decision-unneeded-log-cost.md)。以下是該決策之下、屬於這次實作的選擇。標示「已由負責人確認」的項目是確認過的選擇；其餘是本規格依決策與準則做出的選擇，尚未逐項確認。

- **名稱：入口的查詢是 `Logging.When`，查詢的結果是 `LogGate`，接收介面的查詢是 `IsEnabled`。** 已由負責人確認。
- **查詢的結果是值型別，查詢回傳 `LogGate?`。** 值型別使查詢不配置記憶體。可為 null 的值型別沒有寫入方法，所以省略 `?` 的寫入無法編譯。
  - 否決「回傳參考型別」：省略 `?` 仍可編譯，被篩選掉時在執行期才以 null 參考失敗；不預先建立物件就必須配置記憶體。
- **等級是 Error 時，入口不詢問接收者，一律回傳結果。** G5 不允許 Error 被隱藏，這項保證不應取決於各個接收者的回答。
- **接收介面直接新增成員，不另立選用的介面。** 每個接收者只有一份契約，入口不必在每次查詢時判斷接收者是否支援。代價：既有的接收者都必須修改（見 Handoff）。
- **入口不另外提供只回傳布林值的查詢。** 需要在寫入前執行多個步驟時，寫入日誌的程式可以保留查詢的結果（例如 `if (Logging.When(level, category) is LogGate gate)`）。
- **直接寫入不經查詢。** 它把每筆日誌都交給接收者，行為維持不變。
- **不配置記憶體（C1.4、C4.3）以品質驗證測試檢查，只在編輯器執行。** 已由負責人確認；IL2CPP 與 Android 沒有這項證據（V3）。

## Solution

### Consumer View

本節的主體是 Hypnos Logging 的寫入入口、接收介面與 `LogManager`。使用者是：

- 寫入日誌的程式：遊戲與 Hypnos 各層中呼叫入口的程式。
- 接收者的實作者：`LogManager`，以及使用端或測試自行實作接收介面的程式。

標示 (Committed) 的規則在交付後必須持續成立；標示 (Delivered) 的規則只在交付時檢查。

用語：

- **輸出**：日誌出現在 Unity Console。
- **查詢**：寫入日誌的程式以一個等級與一個分類呼叫 `Logging.When`。
- **查詢的結果**：查詢回傳的 `LogGate`。查詢也可能回傳 null。
- **直接寫入**：`Logging.Record`、`Logging.Debug` 與 `Logging.ReportException`。
- **有效等級**：等級是 `LogLevel` 已定義的值時是它本身，否則是 Error。
- **有效分類**：分類恰有一個位元時是它本身，否則是 `Logging.HypnosCategory`。

有效等級與有效分類是直接寫入對引數的既有處理，這次沿用，不改變。

#### C1 查詢

- **C1.1 (Committed)** 當寫入日誌的程式查詢時，入口必須依查詢當時的狀態，在下列情況回傳查詢的結果，其餘情況回傳 null：
  - 有效等級是 Error；
  - 沒有接上接收者，且有效等級是 Info 以上；
  - 接上了接收者，且接收者對有效等級與有效分類回答「是」（C3.1）。
- **C1.2 (Committed)** 入口必須以有效等級與有效分類判定 C1.1，查詢的結果也必須帶有這兩個值。
- **C1.3 (Committed)** 有效等級是 Error 時，入口必須回傳查詢的結果，且不得詢問接收者。
- **C1.4 (Committed)** 查詢不得輸出或保存任何日誌，不得把日誌交給接收者，也不得配置記憶體，不論它回傳結果或 null。
- **C1.5 (Committed)** 查詢必須能從任何執行緒呼叫，且不得等待其他執行緒，包含正在進行的寫入、輸出與保存。
- **C1.6 (Committed)** 查詢不得丟出例外。若接收者在回答時丟出例外，則入口必須依「沒有接上接收者」的情況判定 C1.1。

#### C2 以查詢的結果寫入

- **C2.1 (Committed)** 查詢的結果必須提供 [Record](../../Docs~/glossary/logging.md#record) 與 [Debug](../../Docs~/glossary/logging.md#debug) 兩種寫入，各自接受主題、內容與欄位。以查詢的結果寫入時，接收者收到的日誌、輸出、保存、null 文字與 null 欄位的處理，以及接收者或 Unity Console 失敗時的處理，都必須與「以該結果帶有的等級與分類、相同的主題、內容與欄位直接寫入同一種用途」相同。
- **C2.2 (Committed)** 查詢的回傳型別必須讓寫入日誌的程式以 `?.` 接在查詢之後寫入。查詢回傳 null 時，主題、內容與欄位的運算式不會執行，也沒有任何日誌交給接收者或輸出。省略 `?` 直接接著寫入必須無法編譯。
- **C2.3 (Committed)** 查詢的結果必須可以保留並重複使用，包含跨影格與跨執行緒。每次以它寫入都依 C2.1 處理，入口不重新查詢。因此：
  - 取得 null 之後篩選條件放寬時，寫入日誌的程式必須重新查詢才會開始寫入；
  - 取得結果之後篩選條件收緊時，以保留的結果寫入的日誌仍交給接收者，由接收者依收到當時的條件處理。
- **C2.4 (Delivered)** 以 `default(LogGate)` 寫入時，入口必須依 C2.1 以等級 Trace 與分類 `Logging.HypnosCategory` 處理，不得丟出例外。

寫入日誌的程式的責任：不得依賴主題、內容與欄位的運算式的副作用。依據是 G12：這些運算式在查詢回傳 null 時必須不執行，沒有更寬鬆的做法能同時滿足它。

#### C3 接收介面的查詢

- **C3.1 (Committed)** 接收介面必須包含一項查詢：給定一個等級與一個分類，回答接收者是否會輸出或保存這個等級與分類的日誌。入口只在接上該接收者、且有效等級不是 Error 時呼叫它，傳入的是有效等級與有效分類。

接收者的責任（依據：G2 與 G12 是對整個 Logging 的要求，入口無法替接收者滿足）：

- 回答必須與它在同一時刻收到該等級與分類的日誌時的處理一致：會輸出或保存的日誌不得回答「否」。
- 必須能從任何執行緒回答，且不得等待其他執行緒。
- 回答時不得配置記憶體。

#### C4 `LogManager` 的回答

- **C4.1 (Committed)** `LogManager` 必須在下列任一條件成立時回答「是」，否則回答「否」：等級是 Error；等級不低於目前的最低等級，且分類在目前的分類篩選之內。回答與[診斷模式](../../Docs~/glossary/logging.md#diagnostic-mode)無關，因為未被篩選掉的 Debug 即使不保存也會輸出。
- **C4.2 (Committed)** 最低等級或分類篩選設定完成之後才開始的查詢，必須依新的值回答。與設定同時進行的查詢可以依設定前或設定後的值回答。
- **C4.3 (Committed)** `LogManager` 回答時不得配置記憶體，也不得等待正在進行的寫入、輸出與保存。
- **C4.4 (Delivered)** 已結束的 `LogManager` 被查詢時，必須依結束當時的最低等級與分類篩選回答，不得丟出例外。

#### C5 不變的行為

- **C5.1 (Committed)** 直接寫入的行為不得改變。直接寫入不得呼叫接收者的查詢，接收者仍收到每一筆直接寫入的日誌。
- **C5.2 (Committed)** `LogManager` 對收到的日誌所做的篩選、輸出與保存不得改變。`Logging.AttachReceiver`、`Logging.DetachReceiver`、`Logging.Print` 與 `Logging.ValidateCategory` 的行為不得改變。

### Architecture View

#### A1 組成

表格｜與這次變更有關的部分（主體種類：型別）

| 名稱 | 所在 | 責任與權限 |
|---|---|---|
| 寫入入口 `Logging` | `Blanketmen.Hypnos.Foundation`（既有） | 接受查詢並把它轉給目前的接收者；判定有效等級與有效分類；建立查詢的結果；處理直接寫入。不擁有篩選條件。 |
| 查詢的結果 `LogGate` | `Blanketmen.Hypnos.Foundation`（新增） | 只攜帶一個有效等級與一個有效分類，並把寫入交給入口。不持有接收者，不知道篩選條件。 |
| 接收介面 `ILogReceiver` | `Blanketmen.Hypnos.Foundation`（既有） | 入口與接收者之間的契約：回答查詢、接收日誌。 |
| `LogManager` | `Blanketmen.Hypnos.LogManagement`（既有） | 唯一擁有並修改最低等級、分類篩選與診斷模式；回答查詢；收到日誌時篩選、輸出與保存。 |

外部角色：寫入日誌的程式；使用端或測試自行實作的接收者。

#### A2 相依與互動

- 程式相依：`Blanketmen.Hypnos.LogManagement` 依賴 `Blanketmen.Hypnos.Foundation`。Foundation 不引用 Module。
- 執行期互動：入口呼叫接收者的查詢；入口把日誌交給接收者。兩者都是同步呼叫，在寫入日誌的程式所在的執行緒上完成。
- 篩選規則只定義在 `LogManager`。入口不得保存或推測任何接收者的篩選條件。
- 有效等級與有效分類的判定只定義一處，入口的查詢與日誌的建立必須共用它。

#### A3 執行緒

- 查詢與寫入可以在任何執行緒上進行，並可同時進行。
- `LogManager` 的最低等級與分類篩選可以由一個執行緒設定，同時由其他執行緒為了回答查詢而讀取。回答查詢的讀取不得取得 `LogManager` 用來保護寫入與保存的鎖。

#### A4 查詢後寫入的流程

1. 寫入日誌的程式以等級與分類呼叫入口的查詢。
2. 入口判定有效等級與有效分類。有效等級是 Error 時，直接到第 5 步。
3. 入口讀取目前的接收者。沒有接收者時，有效等級是 Info 以上就到第 5 步，否則回傳 null。
4. 入口呼叫接收者的查詢。回答「是」到第 5 步；回答「否」回傳 null；丟出例外時依第 3 步「沒有接收者」處理。
5. 入口回傳帶有有效等級與有效分類的查詢結果。
6. 查詢回傳 null 時，寫入日誌的程式的 `?.` 略過寫入，流程結束。
7. 否則寫入日誌的程式以查詢的結果寫入，入口依直接寫入的流程建立日誌並交給接收者。接收者仍依收到當時的條件處理。

### Specification View

本節實現 Consumer View 的 C1–C5 與 Architecture View 的 A1–A4。

#### S1 介面

以下簽章是規範；方法主體、私有成員與檔案內的排列由實作決定。

```csharp
namespace Blanketmen.Hypnos
{
    public interface ILogReceiver
    {
        bool IsEnabled(LogLevel level, uint category);
        void Receive(LogEntry entry);
    }

    public readonly struct LogGate
    {
        public void Record(string subject, string content, params (string Key, string Value)[] fields);
        public void Debug(string subject, string content, params (string Key, string Value)[] fields);
    }

    public static class Logging
    {
        public static LogGate? When(LogLevel level, uint category);
    }
}
```

以下是示例，不是規範：

```csharp
Logging.When(LogLevel.Trace, category)?.Debug("Projectile", $"pos={position}", ("Id", id.ToString()));

LogGate? trace = Logging.When(LogLevel.Trace, category);
foreach (Projectile projectile in projectiles)
{
    trace?.Debug("Projectile", $"pos={projectile.Position}");
}
```

#### S2 `LogGate`

- 位置：`Source/Runtime/Foundation/Logging/LogGate.cs`，命名空間 `Blanketmen.Hypnos`。新增的檔案必須帶有 Unity 的 `.meta` 檔。
- 資料：一個 `LogLevel` 與一個 `uint` 分類，建立後不變。除了語言提供的預設值之外，只有入口能建立它；它不公開等級與分類。
- `Record(subject, content, fields)` 的結果必須與 `Logging.Record(等級, 分類, subject, content, fields)` 相同；`Debug` 對應 `Logging.Debug`。兩者不做任何查詢或篩選。
- 預設值的等級是 Trace、分類是 0；分類經有效分類的判定成為 `Logging.HypnosCategory`（C2.4）。

#### S3 `Logging.When`

- 依 A4 的第 2 到第 5 步執行。
- 有效等級與有效分類的規則：等級不在 `LogLevel.Trace` 到 `LogLevel.Error` 之間時是 `LogLevel.Error`；分類不是恰有一個位元時是 `Logging.HypnosCategory`。這與 `LogEntry` 建立時的規則相同，兩處必須共用同一份實作（A2）。
- 接收者以與直接寫入相同的方式讀取，使其他執行緒的接上與解除對查詢可見。
- 入口是阻止接收者的例外越過邊界的地方：只攔截接收者的 `IsEnabled` 丟出的例外，攔截後依沒有接收者處理，不輸出任何訊息。
- 整個操作不得配置記憶體：不得建立委派、閉包或陣列，不得裝箱。
- 直接寫入（`Record`、`Debug`、`ReportException`）不得呼叫 `IsEnabled`。

#### S4 `LogManager.IsEnabled`

- 回答的條件與 `LogManager` 收到日誌時判定是否處理的條件相同（C4.1）。這個條件只定義一處，查詢與收到日誌時的判定必須共用它。
- 讀取最低等級與分類篩選時不得取得保護寫入與保存的鎖。兩個值的寫入仍在該鎖之內。兩個值必須以其他執行緒的寫入對讀取可見的方式存取；具體寫法由實作決定。
- 兩個值分開讀取。與設定同時進行的查詢可能讀到一個新值與一個舊值，這是 C4.2 允許的結果。
- 不檢查是否已結束。結束後設定不再生效，所以回答依結束當時的值（C4.4）。
- 是否以明確介面實作由實作決定。

#### S5 不變更的部分

- `Logging.Record`、`Logging.Debug`、`Logging.ReportException`、`Logging.Print`、`Logging.AttachReceiver`、`Logging.DetachReceiver`、`Logging.ValidateCategory` 的簽章與行為。
- `LogEntry`、`LogLevel`、`LogKind` 的公開形狀。
- `LogManager` 收到日誌後的處理、設定的驗證，以及它對 Unity 輸出與未處理例外的處理。

### Verification View

本節的主體是實作後的入口、`LogGate` 與 `LogManager`，依據是 Consumer View 的規則。除另有說明外，檢查都是 EditMode 的測試，位於 `Source/Tests/Editor/Foundation/` 與 `Source/Tests/Editor/Modules/Logging/`。

#### V1 測試支援

- `LoggingTests` 的接收者替身必須能設定它對查詢的回答（依等級與分類）、能在回答時丟出例外，並記錄它被查詢的次數與每次收到的等級與分類。它不得替入口決定查詢的結果。
- `ContentExitTests` 與 `GuiConfigTests` 的接收者替身必須實作 `IsEnabled` 並回答「是」。這兩處只為了配合介面，不新增檢查。
- 行為測試留在宣告 `Category("Behavior")` 的測試類別。不配置記憶體的檢查必須放在另外宣告 `Category("QualityVerification")` 的測試類別，Foundation 與 Module 各一個。
- 不配置記憶體的檢查使用 Unity Test Framework 的 `UnityEngine.TestTools.Constraints.Is.Not.AllocatingGCMemory()`。量測前必須先執行同一段程式一次，排除第一次執行的初始化；受測的委派必須在量測之前建立，且不得捕捉變數。

#### V2 驗證安排

表格｜驗證安排（最後三列是交付時的檢查，其餘是保留的測試）

| 檢查項目與出處 | 方法與條件 | 必要證據與判讀 |
|---|---|---|
| 沒有接收者時的查詢（C1.1） | 不接上接收者，以每個等級查詢，並以 `?.` 寫入一筆 Record 與一筆 Debug。內容的運算式會累加計數。 | Info 以上回傳結果，Unity Console 各出現一次、類型與直接寫入相同；Trace 與 Verbose 回傳 null，Unity Console 沒有輸出，計數為 0。 |
| 接上接收者時的查詢（C1.1、C1.4、C3.1） | 替身對指定的等級與分類回答「是」，其餘回答「否」。分別查詢兩種情況，不寫入。 | 回答「是」時回傳結果，回答「否」時回傳 null；替身每次收到的等級與分類與查詢的引數相同；替身沒有收到任何日誌，Unity Console 沒有輸出。 |
| 有效等級與有效分類（C1.2） | 以未定義的等級、分類 0 與有兩個位元的分類查詢，並以回傳的結果寫入。替身回答「是」。 | 未定義的等級：替身沒有被查詢，收到的日誌等級是 Error。無效的分類：替身被查詢的分類與收到的日誌分類都是 `Logging.HypnosCategory`。 |
| Error 不被隱藏（C1.3） | 替身對所有查詢回答「否」。以 Error 查詢。 | 回傳結果；替身沒有被查詢。 |
| 接收者回答時失敗（C1.6） | 替身在回答時丟出例外。分別以 Trace 與 Info 查詢。 | 兩次查詢都沒有例外傳到呼叫端；Trace 回傳 null，Info 回傳結果。 |
| 以查詢的結果寫入（C2.1） | 替身回答「是」。以查詢的結果各寫入一筆 Record 與一筆 Debug，含欄位；另以 null 的主題、內容、欄位鍵、欄位值與 null 的欄位清單寫入。再以相同引數直接寫入。 | 兩種寫法下，替身收到的用途、等級、分類、主題、內容與欄位逐項相同。 |
| 寫入時接收者失敗（C2.1；G3） | 替身回答「是」，但接收日誌時丟出例外。以查詢的結果寫入 Info 與 Trace 各一筆。 | 沒有例外傳到呼叫端；Unity Console 只出現 Info 的那一筆。 |
| 保留的結果（C2.3） | 替身回答「是」時取得結果，再把回答改為「否」，以保留的結果寫入；另在回答「否」時取得 null，把回答改為「是」後重新查詢。 | 以保留的結果寫入時，替身收到日誌且沒有再被查詢；重新查詢回傳結果。 |
| 直接寫入不經查詢（C5.1） | 既有的 `LoggingTests` 預期結果不變；在接上替身後直接寫入的案例加上查詢次數的檢查。 | 既有的預期全部成立；替身被查詢 0 次。 |
| `LogManager` 的回答與實際處理一致（C4.1；C3.1 的接收者責任） | 在既有的「每個等級 × 分類在篩選內外 × 診斷模式開關」案例中，於寫入前以相同的等級與分類查詢。 | 每一組的查詢是否回傳結果，與該組直接寫入是否輸出相同；診斷模式開或關的結果相同。 |
| 最嚴格的篩選（C4.1） | 最低等級為 Error、分類篩選為 0。以 Error 與 Warning 查詢。 | Error 回傳結果，Warning 回傳 null。 |
| 設定立即生效（C4.2） | 依序改變最低等級與分類篩選，每次改變後立即查詢。 | 每次查詢都反映剛設定的值。 |
| 保留的結果與 `LogManager`（C2.3） | 最低等級為 Trace 時取得 Trace 的結果，再把最低等級設為 Warning，以保留的結果寫入一筆 Record。 | 該筆沒有輸出，也沒有保存。 |
| 入口不配置記憶體（C1.4） | 品質驗證測試。分別：沒有接收者、以 Trace 查詢並以 `?.` 寫入；替身回答「否」、以 Trace 查詢並以 `?.` 寫入；沒有接收者、以 Info 查詢但不寫入。寫入的內容與欄位運算式會配置記憶體。 | 三者都沒有任何 GC 配置。 |
| `LogManager` 不配置記憶體（C4.3） | 品質驗證測試。接上 `LogManager`，分別以「低於最低等級」與「分類不在篩選內」查詢並以 `?.` 寫入；另以會回傳結果的等級與分類查詢但不寫入。 | 三者都沒有任何 GC 配置。 |
| 既有的 `LogManager` 行為（C5.2） | 既有的 `LogManagerTests` 不修改預期結果。 | 全部通過。 |
| 省略 `?` 無法編譯（C2.2） | 交付時檢視 `Logging.When` 的回傳型別。 | 回傳型別是 `LogGate?`（`Nullable<LogGate>`），而 `Nullable<LogGate>` 沒有 `Record` 與 `Debug`。 |
| 查詢不等待（C1.5、C4.3） | 交付時檢視 `Logging.When` 與 `LogManager.IsEnabled` 的程式。 | 兩者都沒有取得鎖，也沒有呼叫會等待的操作。 |
| 預設值與已結束的 `LogManager`（C2.4、C4.4） | 交付時執行一次：以 `default(LogGate)` 寫入；取得 `LogManager` 的接收介面後結束它，再直接向它查詢。 | 前者：接收者收到等級 Trace、分類 `Logging.HypnosCategory` 的日誌。後者：沒有例外，回答依結束當時的值。 |

C2.2 中「查詢回傳 null 時運算式不執行」由 C# 語言對 `?.` 的規定保證，不另外安排測試；第一列的計數只用來確認回傳的確實是 null。

測試安排的變更：在既有的測試中加入檢查時，測試名稱必須仍然陳述它的行為；名稱不再相符時必須改名，或把新的檢查另立一個測試。既有測試陳述的需求都不撤回。

#### V3 證據限制

- 所有測試只在編輯器（Mono）執行。IL2CPP、Standalone 播放器與 Android 沒有這次變更專屬的證據，包含不配置記憶體這一項。
- `Is.Not.AllocatingGCMemory()` 只計算受測委派在目前執行緒上的 GC 配置。
- 「查詢不等待」與「省略 `?` 無法編譯」只有交付時的檢視，沒有保留的測試。
- C4.2 中「與設定同時進行的查詢」沒有並行的測試；該情況允許兩種結果，沒有可判定違反的觀察。

## Handoff

### 進度

- 2026-12-28 規格完成。負責人指示依規格實作；Decisions 中未逐項確認的選擇照規格採用。
- 2026-12-28 實作完成，並通過獨立稽核。變更在 `develop`（`6029e29`）的工作目錄，尚未提交。沒有建立任務記錄。
- 設計準則（G5 的修改與 G12）與決策已寫入 `develop` 的工作目錄，尚未提交。

### 交付狀態

表格｜各規則的檢查（測試名稱省略命名空間；「保留」指檢查留在版本庫中）

| 規則 | 確立它的檢查 | 保留 |
|---|---|---|
| C1.1 | `LoggingTests.WithoutAReceiverOnlyInfoAndAboveAreWrittenThroughAQuery`、`LoggingTests.TheAttachedReceiverDecidesWhichQueriesAreAcceptedWithoutGettingAnEntry` | 是 |
| C1.2 | `LoggingTests.QueriesWithAnUndefinedLevelAreHandledAsError`、`LoggingTests.QueriesWithAnInvalidCategoryAreHandledAsHypnos` | 是 |
| C1.3 | `LoggingTests.ErrorQueriesAreAlwaysAcceptedWithoutAskingTheReceiver` | 是 |
| C1.4 | 不輸出、不交給接收者：`LoggingTests.TheAttachedReceiverDecidesWhichQueriesAreAcceptedWithoutGettingAnEntry`。不配置記憶體：`LoggingAllocationTests` 的三個測試。 | 是 |
| C1.5 | 從其他執行緒查詢：`LoggingTests.QueriesFromAnotherThreadGetTheReceiversAnswer`。不等待：交付時檢視，`Logging.When` 沒有取得鎖，也沒有呼叫會等待的操作。 | 前者是；後者否 |
| C1.6 | `LoggingTests.ReceiverFailureDuringAQueryIsSilentAndHandledAsIfNoReceiverWereAttached` | 是 |
| C2.1 | `LoggingTests.WritingThroughAQueryDeliversTheSameEntryAsWritingDirectly`、`LoggingTests.ReceiverFailureDuringAWriteThroughAQueryFallsBackToTheConsole`、`LoggingTests.WithoutAReceiverOnlyInfoAndAboveAreWrittenThroughAQuery` | 是 |
| C2.2 | 交付時檢視：`Logging.When` 的回傳型別是 `LogGate?`，`Nullable<LogGate>` 沒有 `Record` 與 `Debug`。查詢回傳 null 時運算式不執行，另由 `LoggingTests.WithoutAReceiverOnlyInfoAndAboveAreWrittenThroughAQuery` 的計數確認。 | 檢視否；計數是 |
| C2.3 | `LoggingTests.ARetainedQueryResultKeepsWritingWithoutAskingTheReceiverAgain`、`LoggingTests.ANewQueryFollowsTheReceiversCurrentAnswer`、`LogManagerTests.ARetainedQueryResultIsFilteredByTheMinimumLevelAtTheTimeOfWriting` | 是 |
| C2.4 | 交付時執行一次，通過：以 `default(LogGate)` 寫入 Record 與 Debug 各一筆，接收者收到等級 Trace、分類 `Logging.HypnosCategory` 的日誌，沒有例外。 | 否 |
| C3.1 | 與 C1.1 到 C1.3 相同的測試；接收者替身記錄每次被查詢的等級與分類。 | 是 |
| C4.1 | `LogManagerTests.OnlyMatchingEntriesAndErrorsPassQueriesAndAreDisplayedAndDebugRequiresDiagnosticModeForSaving`、`LogManagerTests.TheStrictestFiltersAcceptOnlyErrorQueries`。兩者除了查詢之外，也直接經接收介面詢問 `LogManager`。 | 是 |
| C4.2 | `LogManagerTests.QueriesFollowFilterChangesImmediately` | 是 |
| C4.3 | 不配置記憶體：`LogManagerAllocationTests` 的三個測試。不等待：交付時檢視，`LogManager` 回答時沒有取得鎖。 | 前者是；後者否 |
| C4.4 | 交付時執行一次，通過：`LogManager` 結束後再設定最低等級與分類篩選，直接經接收介面詢問，回答依結束當時的值，沒有例外。 | 否 |
| C5.1 | `LoggingTests.DirectWritesReachTheReceiverWithoutAskingIt`；既有的 `LoggingTests` 預期結果沒有修改，全部通過。 | 是 |
| C5.2 | 既有的 `LogManagerTests` 預期結果沒有修改，全部通過。 | 是 |

與 V2 的差異：

- 「直接寫入不經查詢」另立一個測試，沒有加在既有的案例中。
- C4.1 的兩個測試多了直接經接收介面詢問 `LogManager` 的檢查。入口對 Error 不詢問接收者，只靠查詢無法觸及 `LogManager` 自己對 Error 的回答。
- 多一個從其他執行緒查詢的測試（C1.5）。
- 既有的測試 `OnlyMatchingEntriesAndErrorsAreDisplayedAndDebugRequiresDiagnosticModeForSaving` 加入查詢的檢查後改名為 `OnlyMatchingEntriesAndErrorsPassQueriesAndAreDisplayedAndDebugRequiresDiagnosticModeForSaving`；它原有的預期結果沒有改變。

### 已完成的驗證

實作後的驗證，2026-12-28：

- 宿主專案：不在版本庫中的最小專案，Unity 6000.7.0f1、Windows 編輯器（Mono）。它的 `Packages/manifest.json` 以 `file:` 參照本套件並把本套件列入 `testables`，另有 `com.unity.test-framework` 1.9.0、`com.unity.modules.physics`，以及內嵌的 UniTask 2.5.11。
- EditMode 的全部測試：實作前 292 個全部通過；實作後 321 個全部通過。
- PlayMode 的全部測試：實作後 768 個中 746 個通過。失敗的 22 個都在 `Blanketmen.Hypnos.Tests.Gui`，與未修改的程式在同一種宿主專案上失敗的測試完全相同；失敗發生在 TextMesh Pro 的設定讀取與等待 GUI 逾時，不是這次變更造成的。接收者替身被修改的 `GuiConfigTests` 全部通過。
- 新增的測試都看過失敗的結果：行為尚未實作時失敗，或暫時破壞實作後失敗，還原後通過。`QueriesFromAnotherThreadGetTheReceiversAnswer` 例外，沒有失敗的紀錄。
- 獨立稽核由沒有參與實作的一方進行。結論：正式程式符合 C1 到 C5、A1 到 A4 與 S1 到 S5。稽核指出的三項缺陷已修正並經複查：`LogManager` 對 Error 的回答沒有測試能觸及；接收者失敗的測試分不出輸出的是哪一筆；`Logging` 的成員排列不符檔案排列的標準。

設計時的探測，2026-12-28 在桌面 .NET（SDK 11.0.101；函式庫為 netstandard2.1、C# 語言版本 9）以拋棄式的程式實測。這些是觀察到的行為，不是需求，也不是 Unity 上的證據。

- 回傳 `Nullable<struct>` 的查詢接 `?.` 寫入：回傳 null 時，每次呼叫配置 0 bytes，引數的運算式沒有執行；執行中把條件放寬後，同一行呼叫立即寫入。
- 保留查詢的結果在迴圈內重複使用：每次配置 0 bytes。
- 省略 `?`：編譯失敗，CS1061。
- 對照：以 `Func<string>` 延後內容，每次配置 24 bytes；先組好內容再交給入口，每次配置 211 bytes。
- Unity 6000.7 的文件記載 C# 語言版本為 9.0。

### 未解決的事項

1. **IL2CPP 與播放器上沒有不配置記憶體的證據。** 負責人已確認這次只在編輯器取得證據。品質驗證測試在編輯器中確認過能偵測配置（暫時破壞實作時失敗）；其他環境沒有確認。
2. **G11 所列的平台與「Foundation 全層支援 iOS」的決定不一致。** G11 只列 Standalone 與 Android ARM64。這不影響本規格的規則，但影響 G11 的對照範圍，需另行決定。
3. **版本庫中沒有可執行測試的宿主專案。** 本套件所在的 `TheWorld-Client` 因它自己 `Assets/Source` 的編譯錯誤，無法在批次模式執行測試。這次使用的最小宿主專案不在版本庫中；它沒有匯入 TMP Essential Resources，22 個 Gui 的 PlayMode 測試在其中失敗。
4. **測試多出分析器警告。** `LoggingTests` 的靜態欄位 `WriteArguments` 使該檔多出 Unity 分析器警告 UAL0010 與 UAL0013。套件既有的程式有相同的警告，這次沒有處理。

### 一次性的影響

- 這是破壞性的介面變更：`ILogReceiver` 新增 `IsEnabled`。使用端自行實作的接收者必須加上它，並滿足 C3 所列的接收者責任。套件內的四個接收者（`LogManager` 與三個測試替身）已加上；`TheWorld-Client` 的 `Assets` 中沒有實作 `ILogReceiver` 的程式。
- 既有的呼叫點不必修改。使用端要讓不輸出也不保存的日誌不組出內容時，把該處改為查詢後寫入。
