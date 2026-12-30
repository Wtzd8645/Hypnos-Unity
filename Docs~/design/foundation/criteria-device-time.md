# Foundation 裝置時間設計準則

本準則適用於 Hypnos（C#）Foundation 的[裝置時間](../../glossary/chrono.md#device-time)讀取入口。[Foundation 設計準則](criteria.md)的全部要求也適用於本功能。

## Goals

### G1 讀取裝置時間

任何層的程式都能從任何執行緒讀取裝置時間。

### G2 測試可控

測試可指定讀到的時間，並在結束後恢復。

## Non-goals

- 判斷裝置時間是否可信。
- 提供本地時區的時間或格式化。
- 在正式執行中以其他來源取代裝置時間。
