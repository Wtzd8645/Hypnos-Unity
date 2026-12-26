# 自建資源包系統，不使用 Addressables

Hypnos Resource（C#）直接以 Unity 的 AssetBundle 自建[資源包](../../glossary/resource.md#asset-bundle)的打包、下載、版本切換與載入流程，不依賴 Addressables。這項決定依據[設計準則](criteria.md)中的下載控制（G5）與相容範圍（G12）需求。

Addressables 是 Unity 提供的同類方案，已包含相依追蹤、引用計數、快取與內容更新。它的 2.9.1 版需要 Unity 2023.1 以上，內建的下載也不能從中斷處繼續。自建後，[清單](../../glossary/resource.md#manifest)格式、版本切換與下載都由模組控制，不受 Addressables 升版影響，使用端專案也不必安裝它。

## Rejected Alternatives

- **以 Addressables 為底層**：2.9.1 版不支援 Unity 2021.3，無法滿足 G12；下載中斷後不能續傳，無法滿足 G5。
- **不設模組，直接使用 Addressables**：同樣無法滿足 G5 與 G12，內容釋放、失敗呈現與更新流程也會分散在各專案中。

## Consequences

- 相依追蹤、引用計數、下載、快取清理、增量建置與編輯器工具都須自行維護。
