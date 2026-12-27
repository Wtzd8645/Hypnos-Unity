# 實作規格｜內容建置設定與播放器建置

| 項目 | 內容 |
|---|---|
| 狀態 | 方案已確認（2026-12-28），尚未實作。 |
| 系統與範圍 | Hypnos Resource 的建置工具（`Blanketmen.Hypnos.Editor` 的 `Source/Editor/Managers/Build/`），以及 Runtime 的 `EditorContent`。 |
| 負責人 | 需求與範圍由 Neo 決定。 |
| 適用版本 | Hypnos `develop`（`12d4c26` 之後）；Unity 6000.7。 |
| 需求基線 | [Resource 設計準則](../../Docs~/design/resource/criteria.md)。 |
| 相關決策 | [內容建置設定由 Build Profile 參照，建置播放器時一併建置內容](../../Docs~/design/resource/decision-content-build-settings.md)。 |

## Context

現況：要打包哪些[資源群組](../../Docs~/glossary/resource.md#asset-group)、為哪個平台打包，記錄在 Hypnos 自有的 Edition 裡，存放於使用端專案的 `Build/BuildConfig.xml`，由 Build Editor 視窗編輯。只有從這個視窗的按鈕建置的播放器才帶有[內建內容](../../Docs~/glossary/resource.md#built-in-content)：把內建內容交給播放器的掛鉤只在 Hypnos 自己發起的建置中動作，而那個入口不對外公開、固定使用開發版選項、不會先重新建置內容。

問題：使用端以 Unity 的命令列（`unity build --profile`）或 Build Profiles 視窗建置時，播放器沒有內建內容，而且沒有任何錯誤。使用端無法把建置納入自己的命令列或自動化流程。平台也同時記錄在 Edition 與 Unity 的 Build Profile 兩處。

目的：使用端以 Unity 的任一建置入口都得到帶有內建內容的播放器，且不必維護 Hypnos 專屬的建置設定。

涵蓋：

- [內容建置設定](../../Docs~/glossary/resource.md#content-build-config)與它和 Build Profile 的關係。
- 建置播放器時的內容建置與帶入。
- 內容的輸出位置、單獨建置內容的介面、編輯器中使用已建置內容的方式。
- Content Build 視窗。
- 移除 Edition、`Build/BuildConfig.xml` 的讀寫與 Build Editor 視窗。

不含：

- 資源群組的打包規則、增量建置、資源包保護、內建內容的挑選方式。這些維持現況。
- 執行期的下載、版本切換與載入。
- 直接載入（`EditorContent.Direct`）。
- 使用端專案的遷移（見 Handoff）。

延後：不自動建置、沿用最近一次建置的選項。

## Criteria

- Resource 設計準則 G1（跨專案使用）、G6（版本一致）、G12（相容範圍）、G13（隨播放器建置），以及非目標「建置播放器，或決定播放器的版本號、輸出位置與建置選項」。
- 限制（出處：本版本庫採用的工程標準）：Runtime 的程式不得依賴只在編輯器使用的程式；序列化欄位必須是私有的；預期內的失敗以回傳值表示；每個 NUnit 測試類別必須以 `Category` 宣告測試類型。

表格｜目標與規則的對照

| 目標 | 規則 |
|---|---|
| G1 跨專案使用 | C2.1、C2.3、C4.1、C4.2 |
| G6 版本一致 | C5.2 |
| G12 相容範圍 | C2.1（證據限制見 V3） |
| G13 隨播放器建置 | C2.1、C2.2 |
| 非目標：建置播放器 | C7.1 |

## Decisions

主要方向與被否決的替代方案記錄在[決策](../../Docs~/design/resource/decision-content-build-settings.md)。以下是該決策之下、屬於這次實作的選擇。

- **在 `BuildPlayerProcessor.PrepareForBuild` 建置內容。** 這個階段 `BuildPipeline.isBuildingPlayer` 為 false，Scriptable Build Pipeline 可以建置資源包。各建置入口在這個階段取得的作用中 Build Profile 都是被建置的那一個（見 Handoff 的實測）。
  - 否決「在 `IPreprocessBuildWithReport.OnPreprocessBuild` 建置」：這時 `isBuildingPlayer` 已為 true，Scriptable Build Pipeline 會拒絕建置。
- **內容建置的核心介面以「內容建置設定、Build Profile 名稱、平台」為輸入。** 這讓內容建置可以在沒有 Build Profile 資產的情況下被呼叫與測試。代價：同名檢查（C3.2）只在經由 Build Profile 的入口執行，直接呼叫核心介面的程式自行負責名稱。
  - 否決「核心介面直接接受 Build Profile」：Unity 沒有公開非作用中 Build Profile 的平台，介面無法自行得知要為哪個平台建置；每個內容建置的測試也都得先建立 Build Profile 資產。
- **Content Build 視窗的預覽與建置都只針對作用中的 Build Profile。** 打包計畫取決於平台，而 Unity 只公開作用中 Build Profile 的平台。其他 Build Profile 仍可在視窗檢視、指定或卸下設定、編輯資源群組清單。代價：要看另一個 Build Profile 的打包計畫，必須先把它設為作用中；平台不同時，Unity 會重新匯入資源。
  - 否決「從 Build Profile 資產的序列化資料讀出平台，讓任何 Build Profile 都能預覽」：平台存在未公開的序列化欄位 `m_BuildTarget`，讀取它依賴 Unity 沒有承諾不變的欄位名稱。
- **不宣告 `[BuildProfileSettingsProvider]`。** Unity 只接受自家套件來源的提供者，其餘會被忽略並在記錄檔留下警告，所以宣告了也不會出現在 Build Profiles 視窗。
- **內容失敗以 `BuildFailedException` 中止播放器建置。** 這是 Unity 為建置回呼規定的失敗表示方式。
- **既有的 `Releases/<id>_<name>/` 不遷移。** 內容可以重新建置。
  - 否決「自動搬移到新的位置」：Edition 與 Build Profile 的對應只有使用端知道。

## Solution

### Consumer View

本節的主體是 Hypnos Resource 的建置工具。使用者是：使用端專案的建置流程（命令列、自動化流程、在 Build Profiles 視窗操作的人）、使用端的編輯器程式與測試、使用端的執行期設定，以及操作 Content Build 視窗的內容製作者。

標示 (Committed) 的規則在交付後必須持續成立；標示 (Delivered) 的規則只在交付時檢查。

用語：

- **被建置的 Build Profile**：建置入口指定了 Build Profile 時是該 Profile；沒有指定時是作用中的 Build Profile。
- **帶有設定**：Build Profile 參照了一份內容建置設定。
- **平台**：Unity 的 `BuildTarget`。
- **輸出目錄**：一個 Build Profile 的內容輸出位置（C3.1）。

#### C1 內容建置設定

- **C1.1 (Committed)** 內容建置設定必須是可獨立存放的資產，內容只有一份資源群組清單。
- **C1.2 (Committed)** 同一份內容建置設定必須可以被多個 Build Profile 參照。建置工具對一個 Build Profile 只採用一份內容建置設定。
- **C1.3 (Committed)** 使用端的編輯器程式必須能從 Build Profile 取得它參照的內容建置設定，並讀取與設定其資源群組清單。

#### C2 建置播放器

適用於 Unity 的所有播放器建置入口：`unity build --profile`、`Unity.exe -activeBuildProfile … -build`、Build Profiles 視窗，以及 `BuildPipeline.BuildPlayer` 的兩種選項型別。

- **C2.1 (Committed)** 當播放器建置開始，且被建置的 Build Profile 帶有設定時，建置工具必須先以該設定、該 Build Profile 的名稱與這次建置的平台建置[內容](../../Docs~/glossary/resource.md#content)，再讓播放器帶有：
  - 這次[內容版本](../../Docs~/glossary/resource.md#content-version)的[清單](../../Docs~/glossary/resource.md#manifest)；
  - 設定中內建群組的檔案，以及它們相依的檔案；
  - 保留這次內容版本全部[資源包](../../Docs~/glossary/resource.md#asset-bundle)所需型別的連結設定，包含不是內建的群組。
- **C2.2 (Committed)** 若 C2.1 的內容建置或內建內容的準備失敗，則建置工具必須使播放器建置失敗，不得產出播放器，並必須在建置記錄中指出失敗的位置與原因。內容建置的失敗包含：清單中有遺失的資源群組、資源群組的檢查有錯誤、資源包無法建置（例如場景有未儲存的變更）。內容建置失敗時，輸出目錄中先前發布的內容版本與最近一次成功建置的紀錄必須維持不變。內容建置成功而內建內容的準備失敗時，輸出目錄保有這次成功建置的內容版本與紀錄。
- **C2.3 (Committed)** 當被建置的 Build Profile 沒有帶設定，或沒有作用中的 Build Profile 時，建置工具不得在播放器加入任何內容或連結設定，也不得使建置失敗。

使用端的責任：以建置報告、`unity build` 的結束代碼或記錄檔判斷建置成敗。`Unity.exe -build` 在建置失敗時結束代碼仍為 0，這是 Unity 的行為。

#### C3 輸出

- **C3.1 (Committed)** 內容必須輸出到專案根目錄的 `Releases/<Build Profile 名稱>/`。Build Profile 名稱是該資產不含副檔名的檔名。
- **C3.2 (Committed)** 若專案中有兩個以上名稱相同（不分大小寫）的 Build Profile 都帶有設定，則以其中任何一個建置播放器、在 Content Build 視窗建置內容，或以 `EditorContent.LatestBuild` 讀取內容時，建置工具必須失敗並指出這些 Build Profile，不得寫入或讀取該輸出目錄。
- **C3.3 (Committed)** 若 Build Profile 名稱是空白，或含有不能用於檔名的字元，則內容建置必須失敗並指出該名稱。

#### C4 單獨建置內容

- **C4.1 (Committed)** 使用端的編輯器程式必須能以「內容建置設定、平台」取得打包計畫，包含錯誤、警告與預定打包的每一項內容。取得計畫不得寫入輸出目錄，也不得修改或保存設定與資源群組。
- **C4.2 (Committed)** 使用端的編輯器程式必須能以「內容建置設定、Build Profile 名稱、平台」建置內容。以相同的設定、名稱與平台，其內容版本、輸出位置與最近一次成功建置的紀錄，必須與 C2.1 在建置播放器時所做的內容建置相同。
- **C4.3 (Committed)** 內容建置的既有行為必須維持不變：資源群組的檢查、打包規則、增量建置、資源包保護、內建內容的挑選與損毀檢查。這次只把輸入由 Edition 換成內容建置設定、Build Profile 名稱與平台。

#### C5 編輯器中的內容選擇

- **C5.1 (Committed)** `EditorContent.Direct` 的行為不得改變。
- **C5.2 (Committed)** 當執行期設定選用 `EditorContent.LatestBuild`，且編輯器進入播放時，Resource 必須使用作用中 Build Profile 的輸出目錄裡、針對作用中平台最近一次成功建置的內容。一次播放期間只解析一次；播放中重新建置內容，不得讓已在使用的內容混入另一個內容版本。
- **C5.3 (Committed)** 若沒有作用中的 Build Profile、它沒有帶設定、發生 C3.2 的同名情況，或輸出目錄沒有針對作用中平台的有效紀錄，則讀取內容必須失敗並指出原因，不得改用其他 Build Profile 的內容，也不得改為直接載入。
- **C5.4 (Committed)** `EditorContent.LatestBuild` 必須是不帶參數的靜態成員。`EditorContent.LatestBuild(int, string)` 不再存在。

#### C6 Content Build 視窗

- **C6.1 (Delivered)** 選單 `Blanketmen/Hypnos/Content Build` 必須開啟 Content Build 視窗。
- **C6.2 (Delivered)** 視窗必須列出專案中的 Build Profile，標示哪一個是作用中的，以及每一個是否帶有設定。
- **C6.3 (Delivered)** 對選取的 Build Profile，視窗必須能指定、更換與卸下它參照的內容建置設定，並能建立新的設定資產。卸下不得刪除設定資產。
- **C6.4 (Delivered)** 視窗必須能編輯選取的 Build Profile 所參照設定的資源群組清單（新增、移除、調整順序），並把變更存回設定資產。該設定同時被其他 Build Profile 參照時，視窗必須標示。
- **C6.5 (Delivered)** 當選取的是作用中的 Build Profile 且它帶有設定時，視窗必須能預覽打包計畫（錯誤、警告、預定的檔案與資源識別值）、以作用中的平台建置內容，並顯示最近一次成功建置的報告。
- **C6.6 (Delivered)** 當選取的不是作用中的 Build Profile 時，視窗必須停用預覽與建置，並提供把它設為作用中的操作。
- **C6.7 (Delivered)** 視窗不得提供建置播放器的操作。

#### C7 移除的功能

- **C7.1 (Delivered)** 建置工具不得提供建置播放器的入口，也不得讀取或寫入 `Build/BuildConfig.xml`。

### Architecture View

#### A1 組成

表格｜建置工具中與這次變更有關的部分（主體種類：型別）

| 名稱 | 所在 | 責任與權限 |
|---|---|---|
| 內容建置設定 `ContentBuildConfig` | `Blanketmen.Hypnos.Editor`，`Source/Editor/Managers/Build/Content/` | 保存一份資源群組清單。不含建置邏輯，不知道哪些 Build Profile 參照它。 |
| 內容建置器 `ContentBuilder` | 同上（既有） | 依設定與平台計算打包計畫；依設定、名稱與平台建置內容並發布到輸出目錄；準備內建內容。輸出目錄只由它寫入。 |
| Build Profile 內容解析（新增，內部型別，名稱由實作決定） | 同上 | 唯一決定「Build Profile → 內容建置設定與輸出名稱」的地方：取得 Build Profile 參照的設定、判定同名（C3.2）。不建置、不寫檔。 |
| 播放器建置掛鉤 `ContentPlayerProcessor` | 同上（既有） | 在播放器建置中觸發內容建置，把內建內容與連結設定交給 Unity。擁有播放器建置用暫存目錄的生命週期。 |
| 最近建置的安裝內容 `LatestBuildInstallerContent` | 同上（既有） | 編輯器播放時，把作用中 Build Profile 最近一次成功建置的內容提供給執行期。只讀取輸出目錄。 |
| 內容選擇 `EditorContent` | `Blanketmen.Hypnos.Resource`（Runtime，既有） | 只表示選擇了直接載入或最近一次建置。不含任何 Build Profile 的知識。 |
| Content Build 視窗 `ContentBuildWindow` | `Source/Editor/Managers/Build/`（既有） | 操作介面。不擁有建置規則或 Build Profile 的對應規則。 |

外部角色：

- Unity 的 Build Profile：保存它對內容建置設定的參照（存在 Build Profile 資產內）。參照的建立與移除只透過 Unity 的 Build Profile 元件介面。
- Unity 的播放器建置流程：呼叫播放器建置掛鉤。
- Scriptable Build Pipeline：建置資源包。

#### A2 相依與互動

- 程式相依：播放器建置掛鉤、最近建置的安裝內容與 Content Build 視窗，都依賴 Build Profile 內容解析與內容建置器。內容建置器與內容建置設定不依賴 Build Profile。
- Runtime 的 `ResourceManager` 透過既有的 `IEditorContentServices` 介面取得編輯器端的內容，不引用 `Blanketmen.Hypnos.Editor`。
- Content Build 視窗對設定資產的修改只透過 Unity 的序列化介面；對輸出目錄的寫入只透過內容建置器。

#### A3 建置播放器的流程

1. Unity 的播放器建置流程呼叫播放器建置掛鉤的 `PrepareForBuild`。
2. 掛鉤向 Build Profile 內容解析詢問作用中 Build Profile 的設定與輸出名稱。沒有設定時，掛鉤結束，不做任何事。
3. 掛鉤要求內容建置器以該設定、輸出名稱與這次建置的平台建置內容。
4. 掛鉤要求內容建置器把內建內容與連結設定準備到暫存目錄，再把暫存目錄中的內建內容登記為播放器的 StreamingAssets。
5. Unity 稍後向掛鉤詢問額外的連結設定檔時，掛鉤交出暫存目錄中的那一份。
6. 第 2 到第 4 步任何一步失敗時，掛鉤丟出 `BuildFailedException`，Unity 中止播放器建置。

### Specification View

本節實現 Consumer View 的 C1–C7 與 Architecture View 的 A1–A3。

#### S1 內容建置設定

- 型別：`Blanketmen.Hypnos.Editor.Build.ContentBuildConfig`，公開、`sealed`、繼承 `ScriptableObject`，以 `[CreateAssetMenu(menuName = "Hypnos/Content Build Config")]` 提供建立選單。
- 資料：一份有序的 `AssetGroupConfig` 參照清單，以公開屬性 `Groups` 讀寫，序列化的欄位是私有的。預設為空清單。
- 清單中的空項目（參照的資源群組資產已不存在）是有效的資料狀態；它在打包計畫中成為一項錯誤（S3），不在設定本身檢查。
- 設定不保存平台、名稱、版本號或任何 Build Profile 的資訊。

#### S2 輸出目錄

- 位置：`<releases>/<Build Profile 名稱>/`。`<releases>` 預設為 `Releases`，相對於專案根目錄；內容建置器的建構參數可以改指別處。
- 名稱規則：名稱是空白、含有 `Path.GetInvalidFileNameChars()` 的任何字元或反斜線時無效。
- 目錄內的結構維持現況：`AssetBundles/<內容版本識別>/` 存放一個內容版本的檔案與清單；`latest.content` 是最近一次成功建置的紀錄，內含平台、內容版本識別、內建檔案清單與連結設定；`content-build-report.txt` 是 Content Build 視窗寫出的報告。
- 建置工具不讀取、不搬移、不刪除不是由它以目前名稱寫出的目錄。

#### S3 內容建置器的介面

表格｜`ContentBuilder` 的公開操作

| 操作 | 輸入 | 結果 | 規則 |
|---|---|---|---|
| 建構 | `releases`（預設 `Releases`）、資源包保護的提供者（預設為自動尋找） | — | 維持現況。 |
| `Check` | `ContentBuildConfig`、`BuildTarget` | `ContentPlan` | 以設定的清單順序與該平台計算打包計畫。空項目回報為「資源群組設定遺失」的錯誤。每個問題的位置以設定的名稱與清單索引標示。不寫入任何檔案，不修改資產。 |
| `Build` | `ContentBuildConfig`、Build Profile 名稱、`BuildTarget` | `ContentBuildResult` | 先執行 `Check`；計畫有錯誤時回傳失敗的結果，不寫入輸出目錄。名稱無效（S2）時以 `ArgumentException` 表示。其餘流程維持現況：在輸出目錄內的暫存位置建置，成功後才發布內容版本並取代 `latest.content`；失敗時先前的內容版本與紀錄不變。 |
| `TryPrepareInstaller` | Build Profile 名稱、`BuildTarget`、目的地目錄 | 是否成功、失敗原因 | 以該名稱的輸出目錄中、該平台最近一次成功建置的紀錄，在目的地建立內建內容（StreamingAssets 用的目錄）與旁邊的 `link.xml`。紀錄不存在、平台不符、檢查碼不符或檔案損毀時回傳失敗。維持現況的檢查。 |

- 預期內的失敗以回傳值表示（`ContentPlan.Errors`、`ContentBuildResult.Errors`、`TryPrepareInstaller` 的回傳值）；只有引數無效以例外表示。
- 內部識別字中的 edition 必須改成符合新概念的名稱。

#### S4 Build Profile 內容解析

- 取得設定：對一個 Build Profile 以 `GetComponent<ContentBuildConfig>()` 取得它參照的設定；沒有時為「沒有設定」。
- 作用中的 Build Profile：`BuildProfile.GetActiveBuildProfile()`；回傳 null 時為「沒有設定」。
- 解析的結果是下列三者之一，以回傳值表示：
  - 沒有設定；
  - 可用：設定與輸出名稱（Build Profile 的 `name`）；
  - 不可用與原因：同名（列出每個同名 Build Profile 的資產路徑）。
- 同名的判定：掃描專案中所有 Build Profile 資產，不限資料夾；只計入帶有設定的；名稱以不分大小寫、不依文化特性的方式比較。
- 名稱是否有效由內容建置器判定（S2）。

#### S5 播放器建置掛鉤

`ContentPlayerProcessor` 維持 `BuildPlayerProcessor` 與 `IUnityLinkerProcessor` 兩個身分與 `callbackOrder` 0。移除它原有的靜態 `Build` 入口。

狀態：一個靜態的「這次播放器建置的暫存目錄」，沒有時為 null。暫存目錄建立在 `Library/Hypnos/` 之下，每次使用新的名稱。

`PrepareForBuild` 依序：

1. 清除狀態，並刪除 `Library/Hypnos/` 之下先前留下的所有暫存目錄。刪除失敗時記錄警告並繼續。
2. 解析作用中的 Build Profile（S4）。「沒有設定」時結束。「不可用」時丟出 `BuildFailedException`，訊息為原因。
3. 以預設建構的內容建置器呼叫 `Build`，平台取自 `context.BuildPlayerOptions.target`。結果的警告記錄為警告。結果失敗、或名稱無效時丟出 `BuildFailedException`，訊息包含每一項錯誤的位置與原因。
4. 呼叫 `TryPrepareInstaller`，目的地為新的暫存目錄。失敗時丟出 `BuildFailedException`，訊息為失敗原因。
5. 以 `context.AddAdditionalPathToStreamingAssets` 登記暫存目錄中的內建內容，再把狀態設為該暫存目錄。

`GenerateAdditionalLinkXmlFile`：狀態為 null 時回傳 null，否則回傳暫存目錄中的 `link.xml`。

暫存目錄的生命週期：

- 擁有者是 `ContentPlayerProcessor`。
- 暫存目錄不得在該次播放器建置結束前移除。
- 最遲必須在下一次 `PrepareForBuild` 開始時移除（第 1 步），這同時涵蓋播放器建置失敗、被取消與編輯器重新啟動。
- 建議在播放器建置結束後就移除，做法由實作決定。

失敗後的狀態：第 2、3 步失敗時沒有暫存目錄，輸出目錄不變。第 4 步失敗時內容已發布到輸出目錄（它是一次成功的內容建置），沒有暫存目錄。任何一步失敗時播放器都不會產出。

建議：把 `content-build-report.txt` 的寫出移到播放器建置與視窗共用的位置，使視窗顯示的報告反映最近一次建置，不論它從哪裡發起。

#### S6 `EditorContent` 與最近一次建置

- `EditorContent` 只有兩個公開的靜態成員：`Direct` 與 `LatestBuild`，各回傳一個固定的執行個體。移除 `LatestBuild(int, string)`、`EditionId` 與 `EditionName`。
- `ResourceManager` 的判斷維持現況：`Direct` 使用直接載入；其他非 null 的值向 `IEditorContentServices` 取得安裝內容；null 使用播放器的安裝內容。`IEditorContentServices` 的成員形狀可以隨之簡化，由實作決定。
- `LatestBuildInstallerContent`：
  - 建立時解析作用中的 Build Profile（S4），記下輸出目錄。之後不再重新解析。
  - 第一次讀取清單時，以 `EditorUserBuildSettings.activeBuildTarget` 讀取輸出目錄的 `latest.content`，並在這一次讀取中同時取得清單、內建檔案清單與內容版本的位置；之後的讀取都使用這一次的結果。
  - 解析結果是「沒有設定」或「不可用」，或紀錄不存在、平台不符、內容損毀時，讀取清單必須以例外失敗，訊息指出原因與輸出目錄。這與現況缺少或損毀紀錄時的表示方式相同。

#### S7 Content Build 視窗

`ContentBuildWindow` 取代 Build Editor 視窗成為建置工具唯一的視窗，選單項目使用既有的 `EditorId.Build` 排序值。

- Build Profile 清單來自專案中的 Build Profile 資產；作用中的 Build Profile 改變時重新整理。
- 指定與更換設定：先移除 Build Profile 上既有的參照，再加入新的參照，然後保存 Build Profile 資產。只能指定已經存檔的設定資產；尚未存檔的物件會被 Unity 內嵌成 Build Profile 內隱藏的子資產。
- 建立新設定：先把新的 `ContentBuildConfig` 存成資產，再指定。
- 卸下設定：移除參照並保存 Build Profile 資產；設定資產不動。
- 編輯資源群組清單：透過 Unity 的序列化介面修改設定資產並保存，支援復原。
- 預覽：以作用中 Build Profile 的設定與 `EditorUserBuildSettings.activeBuildTarget` 呼叫 `Check`，顯示錯誤、警告與預定的檔案。
- 建置：先解析（S4）；「不可用」時顯示原因、不建置。否則以相同的設定、名稱與平台呼叫 `Build`，顯示結果並寫出報告。
- 設為作用中：呼叫 `BuildProfile.SetActiveBuildProfile`。

#### S8 移除與更名

表格｜移除的項目

| 項目 | 位置 |
|---|---|
| `EditionConfig`、`BuildConfig` | `Source/Editor/Managers/Build/BuildConfig.cs` |
| `BuildConfigFile` | `Source/Editor/Managers/Build/BuildConfigFile.cs` |
| `BuildConfigWindow`（含 `BuildExecutable`、`GetBuildConfigPath`、`GetExecutablePath`） | `Source/Editor/Managers/Build/BuildConfigWindow.cs`、`BuildConfigWindow.View.cs` |
| `EditionItem`、`EditionTreeView` | `Source/Editor/Managers/Build/` |
| Build Editor 視窗的版面與樣式 | `Resource/Editor/BuildConfigWindow.uxml`、`BuildConfigWindow.uss` |
| `ContentPlayerProcessor.Build` | `Source/Editor/Managers/Build/Content/ContentPlayerProcessor.cs` |
| `EditorContent.LatestBuild(int, string)`、`EditionId`、`EditionName` | `Source/Runtime/Modules/Resource/EditorContent.cs` |

- 每個被移除的檔案，其 `.meta` 必須一併移除；每個新增的檔案，其 `.meta` 必須納入版本控制。
- Content Build 視窗的版面中指稱 Edition 的名稱與文字必須改掉。

### Verification View

本節的主體是實作後的建置工具，依據是 Consumer View 的 (Committed) 規則。(Delivered) 的 C6 由交付時的人工操作檢查，不寫成行為測試。

#### V1 測試支援

- 既有的 `ContentBuildFixture` 改為提供一份在記憶體中建立的 `ContentBuildConfig`、一個隨機的輸出名稱與 `EditorUserBuildSettings.activeBuildTarget`，取代 `EditionConfig`。`Group` 輔助方法把建立的資源群組加入該設定。內容建置器的 `releases` 維持指向暫存目錄。
- 需要 Build Profile 的測試：以 `BuildProfile.CreateBuildProfile` 建立暫時的 Build Profile（平台識別取自 `BuildProfile.GetInstalledPlatformModules()` 中的 Windows），把設定存成測試工作區內的資產後加入參照。需要位於不同資料夾的 Build Profile 時，建立後把資產移入測試工作區的子資料夾。測試結束時必須還原原本作用中的 Build Profile（可能是沒有）、刪除建立的 Build Profile 與它造成的空資料夾，並刪除 `Releases/` 之下以該名稱建立的輸出目錄；測試失敗時也必須執行。
- 最近一次建置的測試不進入播放：以 `IEditorContentServices` 建立安裝內容，這是 `ResourceManager` 在播放時取得它的同一個入口。
- 會建置播放器的測試沿用既有的執行條件：作用中的平台是 Windows Standalone，且沒有啟用 Scriptable Render Pipeline；不符合時略過。
- 每個測試類別宣告 `Category("Behavior")`。

#### V2 驗證安排

表格｜驗證安排（最後一列是交付時的檢查；其餘皆為 EditMode 的行為測試，位於 `Source/Tests/Editor/Modules/Resource/`）

| 檢查項目與出處 | 方法與條件 | 必要證據與判讀 |
|---|---|---|
| 播放器帶有內建內容與連結設定（C2.1；G13） | 設定含一個內建的原始檔案群組與一個非內建的資源包群組。暫時的 Build Profile 參照它，建置前作用中的不是這個 Build Profile。以 `BuildPlayerWithProfileOptions` 建置 Windows 播放器。在 `OnPreprocessBuild` 讀取掛鉤交出的連結設定。 | 建置報告為成功。播放器的 `StreamingAssets/Hypnos` 內：清單與 `Releases/<名稱>/` 這次內容版本的清單逐位元組相同；檔案清單恰為內建群組的檔案；該檔案的內容正確。連結設定含有非內建群組所需的型別。 |
| 單獨建置與播放器建置的內容相同（C4.2、C3.1） | 接續上一項，以預設建構的內容建置器、相同的設定、名稱與平台呼叫 `Build`。 | 內容版本識別與上一項相同；結果的目錄位於 `Releases/<名稱>/` 之下。 |
| 內容失敗時不產出播放器（C2.2） | 設定的清單含一個空項目。暫時的 Build Profile 參照它，建置播放器。 | 建置報告為失敗；輸出位置沒有播放器；記錄含有該項目的位置與原因；`Releases/<名稱>/` 沒有新的內容版本。 |
| 沒有設定時不受影響（C2.3） | 暫時的 Build Profile 不參照任何設定，建置播放器。 | 建置報告為成功；播放器沒有 `StreamingAssets/Hypnos`；掛鉤交出的連結設定為沒有。 |
| 同名的 Build Profile（C3.2） | 兩個名稱只差大小寫、位於不同資料夾的 Build Profile 都參照設定。分別：建置其中一個的播放器；把其中一個設為作用中後，以 `EditorContent.LatestBuild` 讀取清單。 | 播放器建置報告為失敗，記錄列出兩個 Build Profile；讀取清單以例外失敗；`Releases/` 沒有該名稱的目錄。 |
| 名稱無效（C3.3） | 以空白名稱與含不合法字元的名稱呼叫 `Build`。 | 兩者都以引數錯誤失敗，沒有寫入任何目錄。 |
| 打包計畫（C4.1） | 既有的資源群組測試改以設定與平台呼叫 `Check`；另加清單含空項目的案例。 | 既有案例的預期結果不變；空項目回報為錯誤，位置含清單索引；呼叫前後設定與資源群組資產的內容相同，暫存的 `releases` 目錄不存在。 |
| 既有的內容建置行為（C4.3） | 既有的內容建置、資源包保護、著色器、播放器資產與結束流程的測試，改以設定、名稱與平台呼叫，其餘不變。「另一個 Edition 取不到內建內容」的案例改為「另一個名稱取不到」。 | 既有的預期結果全部不變。 |
| 最近一次建置（C5.2、C5.4） | 暫時的 Build Profile 參照設定並設為作用中，以預設建構的內容建置器建置兩次（第二次內容不同）。建立最近建置的安裝內容並讀取清單；之後再建置第三次，再讀取。 | 第一次讀到第二次建置的清單；第三次建置後，同一個安裝內容讀到的仍是第二次的清單與位置。 |
| 最近一次建置不可用（C5.3） | 分別：沒有作用中的 Build Profile；作用中的 Build Profile 沒有設定；有設定但沒有建置過。 | 三者讀取清單都以例外失敗，訊息指出各自的原因；沒有讀到其他目錄的內容。 |
| 直接載入不變（C5.1） | 既有使用 `EditorContent.Direct` 的測試不修改。 | 全部通過。 |
| 設定的資料與參照（C1.1–C1.3） | 把同一份設定資產加入兩個暫時的 Build Profile；重新載入資產後，從兩者取得設定並讀取清單。 | 兩者取得同一份資產，清單與寫入時相同。 |
| 移除的功能（C7.1） | 交付時搜尋套件的原始碼與資源：S8 所列的型別、成員與檔案，以及對 `BuildConfig.xml` 的引用。 | 搜尋結果為空。 |

測試安排的變更：

- 撤回 `BuildConfigFileTests`。它陳述的需求（`Build/BuildConfig.xml` 的讀寫）已由這次確認的變更撤回。
- 撤回 `ContentBuildTests.PlayerBuildFailsWhenTheEditionHasNoContentBuild`。它陳述的需求（沒有內容建置時播放器建置失敗）由 C2.1 與 C2.2 取代：建置播放器時一律先建置內容。
- 名稱中含 Edition 的測試必須改名，使名稱陳述改變後的行為。

#### V3 證據限制

- 會建置播放器的測試只在「Windows Standalone、未啟用 Scriptable Render Pipeline」的專案執行。在不符合條件的專案中它們被略過，不算通過。
- 上述測試以 `BuildPipeline.BuildPlayer` 進入。命令列與 Build Profiles 視窗的入口和它共用同一個掛鉤；命令列入口另有 Handoff 所列的實測，Build Profiles 視窗的互動操作沒有自動化的證據。
- Android 與 IL2CPP 沒有這次變更專屬的證據。內建內容進入 StreamingAssets 與連結設定進入連結器的機制維持現況。
- C6 的視窗行為沒有自動化的證據。

## Handoff

### 進度

- 2026-12-28 實作完成，C1–C7 全部交付。準則（G13 與一項非目標）、決策、詞彙、程式與測試在分支 `feature/content-build-profile`（由 `develop` 的 `12d4c26` 分出）。
- 經獨立稽核與一輪修正，稽核的結論是可以交付。
- 規格留給實作決定、已經定下的做法：
  - `ContentBuildConfig` 以 `LazyLoadReference<AssetGroupConfig>` 的清單保存資源群組。
  - Build Profile 內容解析是內部型別 `BuildProfileContent`。輸出名稱取自資產的檔名（C3.1），不是物件的 `name`：在 Unity 之外複製或改名資產後，兩者會不同。
  - 內容建置器另外拒絕 `.` 與 `..` 作為名稱，因為它們會離開輸出目錄。
  - `content-build-report.txt` 由 `ContentBuilder.Build` 在每次成功建置後寫出；寫出失敗列為結果的警告，不使建置失敗。
  - 播放器建置的暫存目錄以 `EditorApplication.delayCall` 在建置結束後移除。命令列建置結束時編輯器直接關閉，暫存目錄留到下一次建置開始時清除。
  - `IEditorContentServices.CreateInstaller(EditorContent)` 改為 `CreateLatestBuildInstaller()`。
  - Content Build 視窗：重新指定設定時，會先清除指向已刪除資產的失效參照；同名時按下建置才顯示原因，不建置；視窗開啟時，選取中的設定被修改後自動存檔。

### 已完成的驗證

#### 實作後的驗證

2026-12-28 在 Unity 6000.7.0f1、Windows Standalone（Mono）、未啟用 Scriptable Render Pipeline 的最小宿主專案（以 `file:` 參照本套件）執行。

- Hypnos 全部的 EditMode 測試 292 項、Resource 的 PlayMode 測試 107 項全部通過，沒有略過。

表格｜各規則的檢查與是否保留

| 規則 | 確立它的檢查 | 保留 |
|---|---|---|
| C1.1–C1.3 | `ContentBuildConfigTests.ProfilesShareTheSavedConfigAndItsGroupOrder` | 是 |
| C2.1 | `InstallerPlayerTests.PlayersIncludeContentOnlyFromAnActiveProfileWithAConfig` | 是 |
| C2.2 | `InstallerPlayerTests.ContentErrorsFailThePlayerBuildWithTheirLocationAndReason`（內容建置失敗的部分） | 是 |
| C2.3 | 同 C2.1 的測試：沒有作用中的 Build Profile、Build Profile 沒有設定 | 是 |
| C3.1 | 同 C2.1 的測試（輸出位於 `Releases/<名稱>/`）；`LatestBuildTests.ProfilesReadTheContentBuiltForTheirFileNameWhateverTheirObjectName` | 是 |
| C3.2 | `InstallerPlayerTests.ProfilesWithTheSameNameCanNeitherBuildNorReadContent`（播放器建置與讀取）；視窗的建置以交付時的操作檢查 | 是；視窗的部分否 |
| C3.3 | `ContentBuildTests.InvalidProfileNamesAreRejectedWithoutWritingFiles` | 是 |
| C4.1 | `AssetGroupTests`（含清單有空項目的案例） | 是 |
| C4.2 | 同 C2.1 的測試：內容版本、目錄與 `latest.content` 逐位元組相同 | 是 |
| C4.3 | 既有的內容建置、資源包保護、著色器、播放器資產與結束流程的測試 | 是 |
| C5.1 | 既有使用 `EditorContent.Direct` 的測試，未修改 | 是 |
| C5.2 | `LatestBuildTests.InstallersReadTheLatestBuildOfTheActiveProfileAndKeepItAcrossRebuilds` | 是 |
| C5.3 | `LatestBuildTests` 的三個 `ReadingFails…`；同名的情況見 C3.2 | 是 |
| C5.4 | 套件與測試以不帶參數的成員編譯；交付時搜尋舊成員，結果為空 | 否 |
| C6.1–C6.7 | 交付時以暫時的編輯器測試操作實際的視窗，並擷取畫面 | 否 |
| C7.1 | 交付時搜尋 S8 所列的型別、成員、檔案與 `BuildConfig.xml` 的引用，結果為空 | 否 |

- 命令列入口（`unity build <專案> --profile <Build Profile>`，暫時的資產只以公開介面建立）：
  - 帶設定：結束代碼 0；播放器的 `StreamingAssets/Hypnos` 有清單、檔案清單與內建群組的檔案；`Releases/<名稱>/` 有內容版本、`latest.content` 與報告。
  - 設定的清單含空項目：結束代碼 6；沒有播放器；沒有建立輸出目錄；記錄指出設定名稱、清單索引與原因。
  - 沒有設定：結束代碼 0；播放器沒有 `StreamingAssets/Hypnos`。
  - 在 Unity 之外複製出來的 Build Profile（物件名稱與檔名不同）：內容只輸出到以檔名命名的目錄。
- 獨立稽核以突變確認：輸出名稱改用物件名稱、讀取時忽略「沒有作用中的 Build Profile」或「沒有設定」、改讀其他輸出目錄、播放器建置與單獨建置的紀錄不同、沒有作用中的 Build Profile 時改用其他 Build Profile、不清除暫存目錄、名稱錯誤的訊息不含名稱、不快取清單、同名判定區分大小寫，每一項都有測試失敗。

#### 設計時的探測

2026-12-28 在 Unity 6000.7.0f1、Windows Standalone（Mono）、`unity` CLI 1.3.0 上，以拋棄式的探測程式實測。這些是觀察到的行為，不是需求。

- 在 `PrepareForBuild` 內，`BuildProfile.GetActiveBuildProfile()` 在下列入口都是被建置的 Build Profile：`unity build --profile`；`Unity.exe -activeBuildProfile … -build`；以 `BuildPlayerWithProfileOptions` 建置非作用中的 Build Profile（此入口會把它設為作用中，建置後仍是）；以 `BuildPlayerOptions` 建置（取得作用中的 Build Profile）。
- 在 `PrepareForBuild` 內 `BuildPipeline.isBuildingPlayer` 為 false，內容建置成功；`OnPreprocessBuild` 時為 true。
- 在 `PrepareForBuild` 丟出 `BuildFailedException` 或一般例外，都使建置失敗且不產出播放器。`unity build` 的結束代碼為 6；`BuildPipeline.BuildPlayer` 回傳失敗的報告，不丟例外；`Unity.exe -build` 的結束代碼為 0。
- 把已存檔的資產以 `AddComponent` 加入 Build Profile 後，`GetComponent` 回傳那份資產，重新啟動編輯器後仍在；多個 Build Profile 可以參照同一份；`RemoveComponent` 不影響該資產；複製 Build Profile 資產會保留參照。
- `BuildProfile.CreateBuildProfile` 同步建立在 `Assets/Settings/Build Profiles/`；`BuildProfile.SetActiveBuildProfile(null)` 可回到沒有作用中 Build Profile 的狀態；建立、建置、還原與刪除可以在同一次編輯器執行中完成。
- `[BuildProfileSettingsProvider]` 不被接受：套件內與專案 `Assets` 內的提供者都被忽略。

### 未解決的事項

1. **被參照的設定資產遺失時的行為，等待決定。** Build Profile 仍參照一份設定、但該資產已不存在時（例如沒有提交、合併時遺失），`GetComponent` 回傳 null，依 S4 視為「沒有設定」：播放器建置成功、不帶任何內容，也沒有提示；視窗顯示沒有設定，且不能直接清除失效的參照，只能指定另一份設定蓋掉。這個狀態可以辨識：Build Profile 資產內留有一個隱藏的 `ReferencedComponent` 子資產，它的 `m_ReferenceType` 指向 `ContentBuildConfig` 的腳本，`m_Reference` 為空；此時 `AddComponent` 會丟出 `ArgumentException`。這兩個欄位屬於 Unity 的內部型別。要讓建置失敗、只警告，還是維持現狀，尚未決定。
2. **C5.2「一次播放期間只解析一次」的範圍。** 實作是每個最近建置的安裝內容解析一次，也就是每個 `ResourceManager` 一次。使用端在同一次播放中重建 `ResourceManager` 時會取得較新的建置。規則是否涵蓋這種情況，需求沒有說明。
3. **沒有證據的範圍**：
   - Android 與 IL2CPP。
   - 由 Unity 的 Build Profiles 視窗建置，包含場景有未儲存變更時的處理。
   - C2.2 中「內容建置成功、但內建內容的準備失敗」的路徑，只讀過程式，沒有執行。
   - Content Build 視窗：`New…` 的存檔對話框（取消、覆寫既有檔案）、以滑鼠拖曳排序、把不同平台的 Build Profile 設為作用中、淺色主題。
   - C3.2 在視窗建置的路徑只有交付時的檢查，沒有保留的測試。
4. **測試的執行條件比 V1 所寫的窄。** 需要 Build Profile 的測試只在作用中的平台是 `StandaloneWindows64` 時執行，其他平台一律略過；會建置播放器的測試另外要求沒有啟用 Scriptable Render Pipeline。以子模組內嵌 Hypnos 的 ChocoboRacing 啟用了 Scriptable Render Pipeline，播放器測試在那裡會被略過；這次的證據來自上述的最小宿主專案，它不在版本庫中。
5. **Windows 的路徑長度（這次改動之前就存在）。** 內容版本的路徑含兩段 64 字元的雜湊。專案根目錄或 Build Profile 名稱較長時，路徑超過 260 字元：內容建置回報成功，之後讀取清單時失敗。輸出目錄現在使用 Build Profile 名稱，使用端比先前容易遇到。
6. **規格中已過時的內容**（本節以外沒有修改）：
   - 開頭的「狀態」欄仍寫「尚未實作」。
   - S2：「`content-build-report.txt` 是 Content Build 視窗寫出的報告」。現在由內容建置器在每次成功建置後寫出；S3 的 `Build`、S5 結尾的建議與 S7 的「寫出報告」隨之過時。
   - S4：「輸出名稱（Build Profile 的 `name`）」。現在是資產不含副檔名的檔名。
   - V1：「作用中的平台是 Windows Standalone」。實際的條件見第 4 項。
   - V2：
     - 「打包計畫」的「既有案例的預期結果不變」：群組設定遺失的案例，位置由該資產的 GUID 改為設定名稱與清單索引，與 S3 一致。
     - 「最近一次建置」寫建置三次，測試以兩次達到相同的判讀。
     - 「最近一次建置不可用」已加上「存在可被誤讀的已建置內容」的條件。
     - 「沒有設定時不受影響」已加上沒有作用中 Build Profile 的建置。
     - 「單獨建置與播放器建置的內容相同」已加上 `latest.content` 的比對。
     - 「名稱無效」已加上訊息指出該名稱。
     - 另有一項表中沒有的檢查：物件名稱與檔名不同的 Build Profile。
7. **一次原因未確認的測試失敗（不在這次改動的範圍）。** 交付前的一次 PlayMode 執行中，`HttpContentSourceTests.PartialResponseMustProveTheRequestedStartBeforeDelivery` 的一個案例在測試的本機 HTTP 伺服器綁定通訊埠時遇到 `SocketException`（系統緩衝區空間不足或佇列已滿），還沒有執行到要檢查的行為。當時另一個 Unity 執行個體也在執行測試。其餘各次執行與之後的單獨重跑都是 107 項全過。
8. **設計時列為尚未實測、現在已有答案的 Unity 行為**：對已帶有設定的 Build Profile 再次加入同型別的元件，`AddComponent` 丟出 `ArgumentException`；同名的掃描使用 `AssetDatabase.FindAssets("t:BuildProfile")`，涵蓋所有資料夾，沒有使用 `BuildProfile.GetAllBuildProfiles()`。

### 一次性的影響

- 這是破壞性的介面變更：`ContentBuilder` 的 `Check`、`Build`、`TryPrepareInstaller` 的參數改變；`EditionConfig`、`BuildConfig`、`BuildConfigFile` 與 `EditorContent.LatestBuild(int, string)` 移除。
- 使用端專案必須：為每個原本的 Edition 建立 Build Profile 與內容建置設定並加入參照；刪除 `Build/BuildConfig.xml`；把 `EditorContent.LatestBuild(id, name)` 改為 `EditorContent.LatestBuild`；把使用 `BuildConfigFile` 與 `EditionConfig` 的編輯器程式與測試改用新介面；以 Build Profile 建置（例如 `unity build --profile`）。
- 既有的 `Releases/<id>_<name>/` 不再被讀取，可以由使用端自行刪除。
- 使用端在版本控制中忽略 `Releases/` 的設定不受影響。
