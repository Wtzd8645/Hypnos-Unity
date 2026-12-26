# 介面以 uGUI 為基礎

Hypnos GUI（C#）的[介面](../../glossary/gui.md#interface)、元件與視覺特效都以 uGUI 與 TextMesh Pro 建立。這項決定依據[設計準則](criteria.md)中的輸入方式（G5）與介面元件（G8）需求。

模組必須支援鍵盤與手把導覽。Unity 6.7 的 UI Toolkit 已支援執行期的自訂 shader、遮罩裁切與動畫，但[仍不支援自訂導覽順序](https://docs.unity.com/en-us/engine/6000.7/manual/uitoolkits/ui-system-compare)，uGUI 則可以指定每個元件的導覽目標。

## Rejected Alternatives

- **UI Toolkit**：不支援自訂導覽順序，無法依介面需要安排鍵盤與手把的操作順序，不符合 G5。
- **同時支援 uGUI 與 UI Toolkit**：輸入、焦點、排序、轉場與元件都要長期維護兩套。

## Consequences

- 虛擬化清單與樣式等 uGUI 沒有提供的能力，必須由模組或使用端自行維護。
- uGUI 很少更新，引擎新增的介面功能主要出現在 UI Toolkit。
- UI Toolkit 支援自訂導覽順序後，上述理由不再成立，應重新評估。
