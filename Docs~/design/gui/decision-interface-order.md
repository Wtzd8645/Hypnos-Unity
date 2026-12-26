# Window、Dialog 與 Popup 的前後依開啟先後與從屬決定，阻擋另外決定

Hypnos GUI（C#）的[介面](../../glossary/gui.md#interface)種類只依目的區分。[Window](../../glossary/gui.md#window)、[Dialog](../../glossary/gui.md#dialog) 與 [Popup](../../glossary/gui.md#popup) 顯示在同一層：後開啟的在前方，被擁有的介面一定在[擁有者](../../glossary/gui.md#owner)前方。是否阻擋後方的介面不影響前後、從屬與其他規則，只決定後方能否操作：[Screen](../../glossary/gui.md#screen) 與 Dialog 一律阻擋，Window 由使用端在開啟時指定。這項決定依據[設計準則](criteria.md)中的依用途開啟介面（G2）、從屬一致（G3）與輸入歸屬明確（G4）需求。

供玩家檢視內容的 Window，有時可以與其他介面並行使用，有時需要玩家先處理完；要求回應的 Dialog 也可能開啟供玩家參考的 Window。若前後依種類固定，新介面可能顯示在開啟它的介面後方而無法操作，擁有者的規則也必須為此增加例外。改由開啟先後與從屬決定後，不論由哪一種介面開啟，新介面都在前方，而且有無阻擋的 Window 適用相同的規則。

其他種類的前後仍依目的固定。[Callout](../../glossary/gui.md#callout)、[Hud](../../glossary/gui.md#hud) 與 Screen 承載世界資訊與主要活動，因此在上述三種介面後方；[Toast](../../glossary/gui.md#toast)、[Snackbar](../../glossary/gui.md#snackbar) 與 [Tooltip](../../glossary/gui.md#tooltip) 必須在出現時就能看見，因此在前方。

## Rejected Alternatives

- **每個種類固定一層**：由前層的種類開啟後層的種類時，新介面會顯示在後方而無法操作，例如由 Dialog 開啟 Window。
- **由種類決定是否阻擋**：只為了阻擋後方，使用端就必須選用目的不符的種類。
- **阻擋的 Window 使用另一層與不同的擁有規則**：同一種類會有兩套規則，等於增加一個目的相同的種類。
- **由 GUI 系統擁有的 Dialog 永遠在最前方**：擁有者決定存續，不代表重要性。由這種 Dialog 開啟的 Window 會顯示在它後方而無法操作。

## Consequences

- 由 GUI 系統擁有的 Dialog，例如斷線通知，可能被之後開啟的 Dialog 蓋住。玩家必須先處理前方的介面。
- 模組不提供介面的重要性設定。需要玩家優先處理某個介面時，使用端必須自行避免開啟其他介面。
- 使用端必須判斷每次開啟的 Window 是否需要阻擋。
- 再次開啟或按下擁有者時，它仍在自己擁有的介面後方，可能被遮住。
