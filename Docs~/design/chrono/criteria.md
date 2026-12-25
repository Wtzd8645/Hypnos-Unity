# Chrono 設計準則

本準則適用於 Hypnos Chrono 模組（C#），以及 Foundation 的[裝置時間](../../glossary/chrono.md#device-time)讀取入口。

## Goals

### G1 跨專案使用

不同 Unity 專案能共用本模組，無須依賴特定遊戲的[時鐘](../../glossary/chrono.md#clock)配置或對時協定。

### G2 分層控制時間

使用端可分別暫停與調整整體及個別對象的時間[流速](../../glossary/chrono.md#rate)，介面等須照常進行的部分不受影響。

### G3 流速的權威

應用程式的時間流速由本模組決定，引擎時間跟隨它。

### G4 計時

使用端可在任一時鐘上倒數與重複計時。[計時器](../../glossary/chrono.md#timer)隨該時鐘暫停與變速，通知次數不因影格長短增減。

### G5 長影格不暴衝

單一影格過長時，受流速控制的時鐘前進量有上限，[真實時鐘](../../glossary/chrono.md#real-clock)不受此限。

### G6 遠端時間估計

使用端能依[對時樣本](../../glossary/chrono.md#sync-sample)取得[遠端時間](../../glossary/chrono.md#remote-time)，精度足供模擬同步（毫秒級）。估計值不倒退，修正時不產生可察覺的跳動，無法維持時使用端能得知。尚未同步時不提供估計。

### G7 各層可讀裝置時間

需要裝置時間的程式，不論位於哪一層，都能以相同方式從任何執行緒讀取。測試可替換其來源。

### G8 相容範圍

模組相容於 Unity 2021.3 以上版本、.NET Standard 2.1 與 IL2CPP，支援 Standalone 與 Android ARM64。

## Non-goals

- 固定步長時間的管理，沿用引擎。
- 把個別時鐘的流速套用到 Animator、粒子等引擎元件。
- 對時訊息的格式、交換與重連策略。
- 判斷裝置時間是否可信。
- 遊戲世界內的曆法。
- 跨執行保存時間。

## Constraints

- 模組原始碼不引用 Unity 組件，也不使用依賴 Unity 的 Hypnos 元件。
