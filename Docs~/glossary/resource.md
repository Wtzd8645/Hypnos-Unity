# Resource

內容的分組、打包、識別、來源、版本與啟用。

<a id="content"></a>

**內容 (Content)**　資源、場景與[原始檔案](#raw-file)的統稱。

<a id="asset-group"></a>

**資源群組 (Asset Group)**　打包設定的單位，涵蓋一個資料夾內的[內容](#content)。一個群組可產生一個或多個[資源包](#asset-bundle)。

<a id="asset-bundle"></a>

**資源包 (Asset Bundle)**　由[資源群組](#asset-group)建置產生的檔案，內含一個或多個資源或場景。

<a id="asset-id"></a>

**資源識別值 (Asset ID)**　使用端用來指定[內容](#content)的名稱，由[資源群組](#asset-group)名稱與內容在群組資料夾內的相對路徑組成。

<a id="raw-file"></a>

**原始檔案 (Raw File)**　不打包成[資源包](#asset-bundle)，以本機檔案路徑提供給使用端的[內容](#content)。

<a id="content-version"></a>

**內容版本 (Content Version)**　一次建置產生的全部[內容](#content)的固定組合，與 App 版本各自獨立。

<a id="manifest"></a>

**清單 (Manifest)**　描述一個[內容版本](#content-version)所含的檔案、相依關係與[資源識別值](#asset-id)的資料。

<a id="built-in-content"></a>

**內建內容 (Built-in Content)**　隨安裝檔發布的[內容](#content)，不是指 Unity 引擎自帶的資源。

<a id="content-build-config"></a>

**內容建置設定 (Content Build Config)**　列出一次建置要納入哪些[資源群組](#asset-group)的設定，由 Unity 的 Build Profile 參照，同一份可由多個 Build Profile 共用。它只決定納入哪些群組，群組怎麼打包由資源群組自己決定。

<a id="content-source"></a>

**內容來源 (Content Source)**　由使用端提供，讓 Resource 取得[清單](#manifest)與[內容](#content)檔案的元件，例如以 HTTP 從伺服器取得。它只負責交出資料，不判斷資料是否正確。

<a id="activate"></a>

**啟用 (Activate)**　將某個[內容版本](#content-version)設為載入所用的版本。下載完成不代表已啟用。
