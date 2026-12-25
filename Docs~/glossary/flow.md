# Flow

遊戲階段的組成、切換規則與失敗處理。

<a id="flow"></a>

**流程 (Flow)**　遊戲從啟動到結束所經過的階段，以及階段之間的[轉換](#transition)規則。不包含 AI 或角色動作的狀態變化。

<a id="flow-state"></a>

**流程狀態 (Flow State)**　[流程](#flow)中的一個階段，可包含子狀態。子狀態作用時，父狀態也在作用。它不是遊戲進度資料。

<a id="signal"></a>

**訊號 (Signal)**　告知[流程](#flow)某件事已發生的具名通知，例如登入成功。它不指定要前往的[流程狀態](#flow-state)。

<a id="transition"></a>

**轉換 (Transition)**　[流程狀態](#flow-state)收到某個[訊號](#signal)時，前往另一個狀態的規則。父狀態的轉換也適用於它的子狀態。實際離開與進入的過程稱為「切換」。

<a id="failure-state"></a>

**失敗狀態 (Failure State)**　發生未預期的例外，且[轉換](#transition)沒有另行指定去處時前往的[流程狀態](#flow-state)。登入被拒等可預期的失敗不在此列。
