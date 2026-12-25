# Logging

日誌的用途、來源分類與保存範圍。

<a id="record"></a>

**Record**　需要保存、供事後追查的日誌。

<a id="debug"></a>

**Debug**　供開發與排查時即時觀察的日誌。它是用途，不是等級，因此也可以是 Warning 或 Error。

<a id="diagnostic-mode"></a>

**診斷模式 (Diagnostic Mode)**　排查問題時開啟，讓 [Debug](#debug) 也會保存的模式。它不改變等級與[分類](#log-category)的篩選。

<a id="log-category"></a>

**日誌分類 (Log Category)**　由使用端定義、表示日誌來源並供篩選的標記。每筆日誌只屬於一個分類。
