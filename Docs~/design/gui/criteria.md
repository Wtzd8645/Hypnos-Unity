# GUI 設計準則

本準則適用於 Hypnos GUI 模組（C#），包含介面管理、介面元件與視覺特效。

## Goals

### G1 跨專案使用

不同 Unity 專案能共用本模組，無須依賴特定遊戲、素材或內容管理方式。

### G2 介面種類

模組提供 [Hud](../../glossary/gui.md#hud)、[Screen](../../glossary/gui.md#screen)、[Window](../../glossary/gui.md#window)、[Dialog](../../glossary/gui.md#dialog)、[Popup](../../glossary/gui.md#popup)、[Tooltip](../../glossary/gui.md#tooltip)、[Toast](../../glossary/gui.md#toast)、[Snackbar](../../glossary/gui.md#snackbar) 與 [Callout](../../glossary/gui.md#callout) 九種[介面](../../glossary/gui.md#interface)，以及現成的 [Message Box](../../glossary/gui.md#message-box)。

### G3 從屬一致

介面隨[擁有者](../../glossary/gui.md#owner)隱藏、恢復與關閉，不遺留孤立的介面。

### G4 輸入歸屬明確

玩家的操作只會到達目前可操作的介面，使用端能得知 GUI 是否占用輸入。

### G5 輸入方式可選

模組支援指標、[返回](../../glossary/gui.md#back)鍵、鍵盤與手把導覽，由使用端選擇啟用哪些。

### G6 要求必有結果

每個開啟、關閉或等待玩家選擇的要求，都恰好得到一個結果。失敗時可辨識原因。

### G7 啟動期間可用

使用端的內容載入能力就緒前，模組也能顯示介面，且規則與其他介面相同。

### G8 使用期間有效

介面存在期間，其內容不會被卸載；不再使用的內容可釋放記憶體。

### G9 介面元件

模組提供按鈕、文字、大量資料的清單與格狀、分頁捲動、頁籤、安全區域與視覺特效。

### G10 語言切換

執行中切換語言後，已開啟的介面顯示新語言。

### G11 相容範圍

模組相容於 Unity 2021.3 以上版本與 IL2CPP，支援 Standalone 與 Android ARM64。視覺特效只支援 Unity 6000.3 以上版本的 URP。

## Non-goals

- 佈景主題與美術素材。
- 將資料自動綁定到介面。
- 3D 場景內的介面與 VR 介面。
- 決定遊戲何時接收輸入。
