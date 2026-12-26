# GUI

介面的種類、從屬、焦點與返回。

<a id="interface"></a>

**介面 (Interface)**　可由 GUI 獨立開啟與關閉的顯示單位。種類依主要目的區分，與是否阻擋後方介面無關。按鈕與清單是元件，不是介面；也不是指程式語言的 interface。

<a id="screen"></a>

**Screen**　可獨立進入與離開的完整[介面](#interface)。開啟時取代前一個 Screen，離開後回到前一個。它不以是否占滿畫面區分。

<a id="hud"></a>

**Hud**　主要活動進行時，持續呈現狀態或提供快捷操作的[介面](#interface)。

<a id="callout"></a>

**Callout**　跟隨世界物件在畫面上的位置，呈現該物件的資訊或提供對它的操作的[介面](#interface)。

<a id="window"></a>

**Window**　呈現內容或功能，供玩家檢視或操作的浮動[介面](#interface)。

<a id="dialog"></a>

**Dialog**　要求玩家確認、選擇或輸入的[介面](#interface)。

<a id="message-box"></a>

**Message Box**　只有標題、訊息與一組按鈕的 [Dialog](#dialog)，結果是玩家按下的按鈕。

<a id="popup"></a>

**Popup**　暫時顯示、提供與開啟處相關的選項或內容的[介面](#interface)。控制項內建的下拉清單不是 Popup。

<a id="tooltip"></a>

**Tooltip**　玩家指向或選取控制項時，暫時說明該控制項的[介面](#interface)。

<a id="toast"></a>

**Toast**　短暫顯示、只告知玩家的通知。

<a id="snackbar"></a>

**Snackbar**　短暫顯示、告知玩家並提供一個相關動作的通知。

<a id="opener"></a>

**開啟者 (Opener)**　開啟[介面](#interface)時指定的來源，是另一個介面或 GUI 系統本身。

<a id="owner"></a>

**擁有者 (Owner)**　決定某個[介面](#interface)何時隱藏、恢復與關閉的另一個介面或 GUI 系統本身。它由[開啟者](#opener)與介面的種類決定，因此不一定是開啟者，也不一定是顯示在正下方的介面。

<a id="focused-interface"></a>

**焦點介面 (Focused Interface)**　目前接收鍵盤與手把操作的[介面](#interface)，同一時間最多一個。它不是指介面中被選取的控制項。

<a id="back"></a>

**返回 (Back)**　玩家要求離開目前[介面](#interface)的操作，例如按下 Esc、Android 返回鍵或手把的取消鍵。
