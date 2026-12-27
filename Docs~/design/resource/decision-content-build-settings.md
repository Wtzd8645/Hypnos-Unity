# 內容建置設定由 Build Profile 參照，建置播放器時一併建置內容

Hypnos Resource 的建置工具（C#，Unity Editor）以[內容建置設定](../../glossary/resource.md#content-build-config)決定一次建置要納入哪些[資源群組](../../glossary/resource.md#asset-group)。內容建置設定是獨立的資產，由 Unity 的 Build Profile 參照。建置帶有它的 Build Profile 時，建置工具先建置[內容](../../glossary/resource.md#content)，再把[內建內容](../../glossary/resource.md#built-in-content)帶進播放器；內容建置失敗則播放器建置失敗。沒有參照內容建置設定的 Build Profile 不受影響。內容的輸出以 Build Profile 的名稱區分；編輯器中使用已建置的內容時，取作用中 Build Profile 最近一次成功建置的結果。這項決定依據[設計準則](criteria.md)中的跨專案使用（G1）與隨播放器建置（G13）。

播放器的平台、腳本定義與圖形設定都由 Build Profile 決定，內容要在相同條件下建置才與播放器相符，所以設定掛在 Build Profile 上，輸出也以它區分。Unity 的命令列與編輯器都以 Build Profile 為建置單位，建置工具掛在 Unity 的播放器建置流程上，使用端不論從哪個入口建置，都得到帶有內建內容的播放器，不必經過 Hypnos 專屬的入口，也不必在 Hypnos 另外維護一份平台與版本的設定。每次建置播放器都重新建置內容，播放器帶的一定是專案當下狀態的內容。內容建置設定做成獨立的資產，讓多個 Build Profile 可以共用同一份清單。Unity 的 Build Profiles 視窗只顯示 Unity 自家套件提供的設定，所以參照的建立與設定的編輯由 Hypnos 自己的編輯器視窗提供。單獨建置內容的功能保留，對象是作用中的 Build Profile。

## Rejected Alternatives

- **以 Hypnos 自有的 Edition 記錄平台、版本與資源群組，存在專案的設定檔中**：播放器只有從 Hypnos 的建置視窗建置才帶有內建內容，以 Unity 的入口建置會得到沒有內建內容的播放器，無法滿足 G13；平台也在 Hypnos 與 Build Profile 各記一份。
- **只公開一個建置入口，由使用端的建置腳本呼叫**：每個使用端專案都要自備建置方法，從編輯器建置的播放器仍沒有內建內容，無法滿足 G13。
- **Edition 與內容建置設定並存**：兩套設定都能產生內容，播放器帶哪一份取決於從哪個入口建置。
- **內容建置設定內嵌在 Build Profile 資產中**：Unity 會把內嵌的設定隱藏，只能靠自製視窗編輯，多個 Build Profile 也不能共用同一份清單。
- **由內容建置設定反向記錄適用的 Build Profile**：同一個 Build Profile 可能被多份設定列入，需要另外的規則裁決，從 Build Profile 也查不到它的設定。
- **輸出以內容建置設定的名稱與平台區分**：腳本定義或圖形設定不同的 Build Profile 會輪流覆蓋同一份輸出，編輯器取得的最近一次建置不一定是目前條件下建出的。
- **輸出名稱由使用端在內容建置設定上填寫**：多一個要維護且可能重複的欄位，輸出是否混用改由使用端自行負責。
- **提供不自動建置、沿用最近一次建置的選項**：播放器可能帶到與專案現況不符的內容。

## Consequences

- 沒有使用 Build Profile 的專案無法帶入內建內容。
- 每次建置播放器都會建置內容，建置時間隨之增加。
- 共用同一份內容建置設定的多個 Build Profile 各自建置並保存輸出。
- Build Profile 改名後，輸出換到新的位置；兩個同名的 Build Profile 不能都帶有內容建置設定。
- 從 Unity 的 Build Profiles 視窗看不出 Build Profile 是否帶有內容建置設定，要從 Hypnos 的視窗查看。
- 單獨建置內容與編輯器中使用已建置的內容，都只能針對作用中的 Build Profile。
- 建置工具不提供建置播放器的入口，播放器的版本號、輸出位置與建置選項由使用端以 Unity 管理。
