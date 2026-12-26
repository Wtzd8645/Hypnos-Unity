# 介面以 uGUI 為基礎

Hypnos GUI（C#）的[介面](../../glossary/gui.md#interface)、元件與視覺特效都以 uGUI 與 TextMesh Pro 建立。這項決定依據[設計準則](criteria.md)中的介面種類（G2）、介面元件（G9）與相容範圍（G11）需求。

模組必須支援 Unity 2021.3。該版本的 UI Toolkit 在執行期不支援自訂 shader 與遮罩裁切，也無法搭配 Animation Clip 與 Timeline，uGUI 則全部支援。Unity 6000.3 的執行期介面仍以 uGUI 為建議選項，因此同一套基礎能涵蓋全部支援版本。

## Rejected Alternatives

- **UI Toolkit**：在 Unity 2021.3 缺少自訂 shader 與遮罩裁切，無法同時滿足 G9 與 G11。
- **同時支援 uGUI 與 UI Toolkit**：輸入、焦點、排序、轉場與元件都要長期維護兩套。

## Consequences

- 虛擬化清單與樣式等 uGUI 沒有提供的能力，必須由模組或使用端自行維護。
- uGUI 很少更新，引擎新增的介面功能主要出現在 UI Toolkit。
- 最低支援版本提高到 Unity 6000.3 以上時，UI Toolkit 缺少上述能力的理由不再成立，應重新評估。
