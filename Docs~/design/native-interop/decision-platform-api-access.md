# 優先從 C# 直接呼叫平台原生 API，必要時才加入原生程式

這項決策依據[設計準則](criteria.md)中的取得平台功能（G1）、錯誤及早發現（G2）、維護成本（G3）、安裝即可使用（G4）、失敗可辨識（G5）與資源釋放（G6）需求。

部分平台功能只能透過原生 API 取得。直接從 C# 呼叫，可以避免多維護一種語言與一層介面（G3）。但有些 API 需要原生語言的物件或呼叫機制，若由 C# 自行重現，編譯器便無法檢查名稱、型別與簽章（G2）。因此依下列原則選擇呼叫方式：

- C 函式以 `DllImport` 呼叫，Android Java API 以 `AndroidJavaObject` 呼叫。
- C# 必須自行重現原生語言的物件或呼叫機制，或直接宣告會與系統標頭衝突時，才加入原生程式。Apple 平台使用 `.mm`，例如 API 需要 Objective-C 物件、block 或 delegate 時。Android 只有在必須繼承 Java 類別時才使用 Java。

Apple 與 Android 的取捨不同。Unity 沒有提供呼叫 Objective-C 的機制，由 C# 重現的錯誤風險高於維護 `.mm` 的成本，因此以 G2 優先。Unity 已提供呼叫 Java 的機制，C# 不必自行重現，因此以 G3 優先，並接受部分錯誤要到執行時才會發現。

`.mm` 由 Clang 檢查 Apple API 的常數、方法名稱與型別，並由 ARC 管理 Objective-C 物件。它與 C# 之間的介面遵守下列規則：

- `.mm` 放在 `Plugins/iOS/`，依功能分檔，檔名為 `Hypnos<功能名稱>.mm`。
- 匯出的 C 函式以 `Hypnos` 開頭，避免與程式中的其他函式庫撞名。
- 介面只傳遞基本型別、字串、位元組緩衝區與不透明指標。錯誤以回傳碼表示，Objective-C 例外不得傳到 C#。
- 傳回的資源必須註明由誰釋放、如何釋放。系統已提供 C 釋放函式時，C# 可以直接呼叫。
- 系統框架在 `.mm` 的 `.meta` 中以 `FrameworkDependencies` 宣告，不使用建置腳本。

## Rejected Alternatives

- **以共用的 C# 類別操作 Objective-C**：C# 必須自行宣告方法簽章與 block 配置，寫錯時編譯器無法發現，不利於 G2。
- **Android 一律使用 Java**：能在編譯時發現更多錯誤，但 Unity 已提供呼叫機制，仍須為每項功能多維護一種語言與一層介面，不利於 G3。

## Consequences

- `.mm` 必須在 Xcode 中才能編譯，無法只靠 Unity Editor 發現其中的錯誤。
- C# 宣告與 `.mm` 函式的簽章必須人工保持一致，編譯器不會檢查兩者是否相符。
- `AndroidJavaObject` 以字串指定 Java 類別與方法，名稱或參數錯誤要到裝置執行時才會出現。
- 需要攔截 Objective-C 例外時，必須為該 `.mm` 另外啟用編譯設定。
