# Foundation 編輯器支援設計準則

本準則適用於 Hypnos（C#）隨 Foundation 提供的編輯器輔助功能。它們只在 Unity 編輯器中執行，不屬於 Foundation 層，因此 [Foundation 設計準則](criteria.md)不適用於它們。

## Goals

### G1 設定隨專案保存

編輯器工具的設定保存在使用端專案內，可納入版本控制供團隊共用，並在首次需要時自動建立。

### G2 選單集中

Hypnos 的編輯器選單集中在同一個路徑下。

### G3 依賴 Unity 內部資料時可辨識地失敗

功能依賴 Unity 未公開的資料時，Unity 不再提供該資料就以可辨識的方式失敗。
