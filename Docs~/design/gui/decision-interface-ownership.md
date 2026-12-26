# 介面跟隨擁有者隱藏、恢復與關閉，擁有者由開啟者與種類決定

Hypnos GUI（C#）的每個[介面](../../glossary/gui.md#interface)都隨[擁有者](../../glossary/gui.md#owner)一起隱藏、恢復與關閉。使用端開啟介面時只指定[開啟者](../../glossary/gui.md#opener)；若開啟者不能擁有該種類，則由它上層最近可以擁有的介面或 GUI 系統擁有。Screen 一律由 GUI 系統擁有。這項決定依據[設計準則](criteria.md)中的從屬一致（G3）與要求必有結果（G6）需求。

[Window](../../glossary/gui.md#window)、[Dialog](../../glossary/gui.md#dialog) 與 [Popup](../../glossary/gui.md#popup) 通常只在開啟它們的畫面中有意義，但玩家可能暫時切換到另一個 [Screen](../../glossary/gui.md#screen) 再返回。由擁有者決定存續後，返回時能恢復原本開啟的介面，擁有者關閉時也不會留下仍在阻擋操作的介面。不應受畫面切換影響的介面，例如斷線通知，以 GUI 系統為開啟者。

開啟者不一定適合決定存續。Dialog 得到玩家的回應就結束，Popup 與 [Callout](../../glossary/gui.md#callout) 也只在開啟處或世界物件需要它們時存在，但由它們開啟的介面可能仍需使用。因此這三種介面都只能擁有附屬於它們的 Popup。Toast、Snackbar 與 [Tooltip](../../glossary/gui.md#tooltip) 只短暫顯示，不擁有其他介面。Hud、Screen 與 Window 是玩家持續使用的場所，因此與 GUI 系統一樣，可以擁有 Screen 以外的所有種類，與它們是否阻擋後方介面無關。Tooltip 是例外：它說明的是控制項，因此不論種類，一律由控制項所屬的介面擁有。

## Rejected Alternatives

- **切換 Screen 時全部關閉**：返回後，玩家原本開啟的介面不會恢復，無法滿足 G3。
- **介面彼此獨立，由使用端逐一關閉**：任何一條流程漏關，就會留下孤立的介面，無法滿足 G3。
- **由使用端直接指定擁有者，不限制種類**：選單結束時，會一併關閉由它開啟的確認 Dialog，並取消玩家的回應。每個使用端都必須自行避開這些組合。
- **由 Dialog 擁有它開啟的 Dialog**：先開啟的 Dialog 結束時，會一併關閉由它開啟的 Dialog，並取消玩家對後者的回應。
- **開啟者不能擁有時拒絕開啟**：可以擁有的對象依種類與當時的從屬而不同，每個可重用的 Popup 與 Dialog 都必須自行找出它，才能開啟其他介面。

## Consequences

- 使用端必須指定正確的開啟者；指定錯誤會讓介面過早關閉或停留過久。
- 擁有者可能不是開啟者。需要讓 Window、Dialog 或通知隨開啟它的 Popup 或 Dialog 一起關閉時，使用端必須自行關閉它。
- 以 GUI 系統為開啟者的 Popup 或 Dialog 所開啟的介面，除了 Popup 以外也由 GUI 系統擁有，切換 Screen 時不會關閉。
- 擁有者關閉時，等待玩家回應的流程會收到取消，使用端必須處理。
