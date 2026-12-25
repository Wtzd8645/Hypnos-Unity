# 聲音定義以名稱指定分類，不引用 AudioMixerGroup

Hypnos Audio（C#）的[聲音定義](../../glossary/audio.md#audio-cue)只記錄[分類](../../glossary/audio.md#audio-category)的名稱。分類由各專案在模組設定中列出，分類對應的 AudioMixerGroup 也只在該處指定。這項決定依據[設計準則](criteria.md)中的跨專案使用（G1）與分類控制（G5）需求。

聲音定義若從資源包載入，它引用的 AudioMixer 與遊戲入口引用的 AudioMixer 可能是不同的實例。以名稱對應到模組設定，才能確保所有聲音都受同一組分類控制。

## Rejected Alternatives

- **聲音定義直接引用 AudioMixerGroup**：調整音量可能作用在另一份 AudioMixer 上，無法滿足 G5。
- **由模組內建固定的分類**：各遊戲需要的分類不同，無法滿足 G1。

## Consequences

- 分類改名時，須同步更新使用它的聲音定義，並靠檢查找出遺漏。
