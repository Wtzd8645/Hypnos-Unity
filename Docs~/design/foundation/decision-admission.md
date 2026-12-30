# Foundation 收納通用功能，不以已有使用端為條件

Hypnos（C#）的 Foundation 收納不屬於單一技術領域的通用功能，即使 Hypnos 內還沒有使用它的程式。每項收納的功能都要符合 Foundation 設計準則。這項決定適用於 Foundation 的所有功能，依據[設計準則](criteria.md)中的各層直接使用（G2）與通用工具箱（G3）需求。

Foundation 不只供 Hypnos 的 Module 與 Kit 使用，也預先為遊戲提供工具。遊戲需要通用功能時可以直接取用，不必等 Hypnos 自己先用到，也不必各自重寫。

## Rejected Alternatives

- **有使用端才收納**：每項功能的介面都有實際用法可以對照，但遊戲需要 Hypnos 尚未用到的通用功能時，Foundation 沒有可以提供的，只能各自實作。
- **只服務 Hypnos 內部**：Foundation 的範圍最小，但遊戲不能直接使用它，連套用執行設定這類通用功能也要自行重寫。

## Consequences

- 沒有使用端的功能，其介面出自預期的用法而非實際的用法，第一個使用端出現時可能需要修訂。
- 每項功能不論有無使用端，都要持續符合 Foundation 設計準則，包含相容範圍。
