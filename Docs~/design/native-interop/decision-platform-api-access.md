# 優先從 C# 直接呼叫平台原生 API，必要時才加入原生程式

這項決策適用於 Hypnos 套件的所有模組，不包含使用 Hypnos 的遊戲專案。

模組需要的部分平台功能只能透過原生 API 取得。直接從 C# 呼叫，可以避免多維護一種語言與一層介面。但有些 API 需要原生語言的物件或呼叫機制，若由 C# 自行重現，編譯器便無法檢查名稱、型別與簽章，錯誤要到裝置執行時才會出現。因此依下列原則選擇呼叫方式：

- C 函式以 `DllImport` 呼叫，Android Java API 以 `AndroidJavaObject` 呼叫。
- C# 必須自行重現原生語言的物件或呼叫機制，或直接宣告會與系統標頭衝突時，才加入原生程式。Apple 平台使用 `.mm`，例如 API 需要 Objective-C 物件、block 或 delegate 時。Android 只有在必須繼承 Java 類別時才使用 Java。
- 平台呼叫由使用它的模組持有。多個模組共用的通用功能才移到 Foundation。

`.mm` 由 Clang 檢查 Apple API 的常數、方法名稱與型別，並由 ARC 管理 Objective-C 物件。它與 C# 之間的介面遵守下列規則：

- 每個模組使用一個 `Plugins/iOS/Hypnos<模組>.mm`。移到 Foundation 的共用功能另立 Foundation 的檔案。
- 匯出的 C 函式以 `Hypnos` 開頭，避免與程式中的其他函式庫撞名。
- 介面只傳遞基本型別、字串、位元組緩衝區與不透明指標。錯誤以回傳碼表示，Objective-C 例外不得傳到 C#。
- 傳回的資源必須註明由誰釋放、如何釋放。系統已提供 C 釋放函式時，C# 可以直接呼叫。
- 系統框架在 `.mm` 的 `.meta` 中以 `FrameworkDependencies` 宣告，不使用建置腳本。

## Rejected Alternatives

- **以共用的 C# 類別操作 Objective-C**：C# 必須自行宣告方法簽章與 block 配置，寫錯時編譯器無法發現，要到裝置執行時才會出錯。
- **把所有平台呼叫集中到 Foundation**：Foundation 只放通用型別與函式。集中後，它會包含只服務單一模組的功能，各模組的平台需求改變時也都必須修改 Foundation。

## Consequences

- `.mm` 必須在 Xcode 中才能編譯，無法只靠 Unity Editor 發現其中的錯誤。
- C# 宣告與 `.mm` 函式的簽章必須人工保持一致，編譯器不會檢查兩者是否相符。
- `AndroidJavaObject` 以字串指定 Java 類別與方法，名稱或參數錯誤要到裝置執行時才會出現。
