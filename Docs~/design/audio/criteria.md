# Audio 設計準則

本準則適用於 Hypnos Audio 模組（C#），包含 Runtime 與編輯器工具。

## Goals

### G1 跨專案使用

不同 Unity 專案能共用本模組，無須依賴特定遊戲的聲音內容或[分類](../../glossary/audio.md#audio-category)。

### G2 播放方式

使用端可播放單次與循環的聲音，並可採用 2D、固定位置或跟隨物件。個別[播放](../../glossary/audio.md#playback)可暫停、恢復或停止。

### G3 製作者調整

製作者無須修改程式，即可調整聲音的音檔、音量、隨機變化與同時播放上限。

### G4 音樂切換

同時只有一首目前的[音樂](../../glossary/audio.md#music)，切換時可淡入淡出。

### G5 分類控制

使用端可自訂[分類](../../glossary/audio.md#audio-category)，並依分類調整音量與暫停。

### G6 播放數受控

同一個[聲音定義](../../glossary/audio.md#audio-cue)的同時播放數不超過其上限。

### G7 結束可知

使用端能得知每次[播放](../../glossary/audio.md#playback)何時結束。

### G8 相容範圍

模組相容於 Unity 2021.3 以上版本、.NET Standard 2.1 與 IL2CPP，支援 Standalone 與 Android ARM64。

### G9 失效隔離

單一聲音失效不影響其他播放。

## Non-goals

- 錄音與語音通訊。
- 混音情境切換、互動式音樂與多語言台詞語音。
- 保存玩家的音量設定。
- AudioListener 的放置與切換。
