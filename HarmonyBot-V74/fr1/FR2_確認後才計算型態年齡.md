# FR2 — 確認時間與原始 D 點時間分離

**定位**：HarmonyBot V74 第 31 號獨立研究分支，正式 V51 核心不變；全數修改可回復，預設不啟用新模式。

## 已核對程式事實與反例

`BuildConfirmedPivots(bars,endIndex,...,depth)` 的最後可能 D 點索引為 `endIndex-depth`。原研究掃描卻先拒絕 `endIndex-D.Index>10`，再要求 `endIndex-D.Index<=MaxAgeM15Bars`（六至八根）。所以深度 9、10、11、12 的任一型態，即使已正確確認，仍不能通過兩道時間限制；深度 7、8 又會不等程度排除個別家族。

採用十二家族實際設定，且假設 D 剛經過 depth 根 K 棒確認的純數學可達性：**原模式 82／144、修正後 144／144**。這不是實際觀測到的訊號筆數，不可作為預期交易數或回測成果。實際市場型態供給與獲利必須用具因果性的獨立行情測試。

## 新增的可回復 C# 研究開關

`EnableV74ResearchCausalPivotAge` 預設為 `false`：
- `false`：維持原有兩層 `m15Index - d.Index` 年齡門檻，便於重現舊研究結果。
- `true`：研究觀測改用 `m15Index - (d.Index + depth)`，從 D 轉折點被完整確認之後開始計算候選的新鮮度。此值不可能小於零。
- 若同時要求 `EnableV71ExpansionExecution=true`，研究池會直接拒絕新模式，**不把修正後的候選交給資金執行**。
- 新增每尺度「觀測 D、舊版十根限制拒絕、確認後十根限制拒絕、家族舊版到期拒絕、確認後到期拒絕」計數。
- `Signal.CompletionTime` 仍保留物理 D 點發生時間供同事件識別；辨認實際時間由既有 `DetectedUtc=Server.Time` 記錄，**不得用 D 的歷史開盤時間冒充訊號可用時間**。

## 尚未驗證

新模式尚未在 cTrader 或真實逐筆資料執行，不能宣稱新版已增加任何交易、改善任何收益或達成年 Gate。GitHub Actions 先前工作有明確註記 `The job was not started because your account is locked due to a billing issue.`，是帳務層級阻塞，不是已證實的程式編譯錯誤。

本提交採用 `[skip ci]` 防止帳務鎖定期間自動重複啟動失效工作。未得到正式編譯與語意一致性證據前，禁止合併到正式分支或用於實盤；不得動用 2021–2023 封存驗證年度。
