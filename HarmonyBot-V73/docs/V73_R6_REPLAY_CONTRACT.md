# V73-R6 年度重播恢復與資料契約

## 當前治理判定

正式基準 f786b90063a43a5a4dac35a86350ecd8e8b5d3cd。沿用研究分支與 Draft #33。R3 文件的既有授權只涵蓋指定年度。2017 與 2019 作為歷史暖機並未獲得獨立授權。歷史暖機在因果上可以早於評估年度，這與目前資料存取範圍是兩項獨立條件。R6 不將 CSV 當成唯一合法路徑，採用 Broker M1 聯合預熱，但保留範圍限制。

核心最低根數見 TelemetryMath.BarsReady 與 ProtectedCore.OnStart：H4/H1 各 230 根、訊號 Bars 360 根、M1 載入目標 120 根。H4 至少需要 920 個開市小時，尚未包含週末、休市及 CLI 的歷史批次擴展。R5 七月短窗實際載入了更早的四月資料。故無法從根數直接推導一個經實證的最短日曆天數，也不能把年初取得跨年 Bars 當成已授權。

## 唯一必要的治理決策

Director 須決定是否批准僅供 2018/2020 評估的前一年歷史暖機。具體候選範圍為 2017-09-01 至 2017-12-31、2019-09-01 至 2019-12-31 UTC，固定於任何績效觀測前。此範圍是待核准的保守診斷上限，並非已證實的最小需求。禁止暖機期間交易、產生訓練標籤或計入評估。資料不應跨過該範圍下界，也不得讀到 2021。

若保持僅授權年度內資料，替代規格為 Partial-year DEV Diagnostic。先以只含該年度的封存行情或可證明的伺服器取數限制，阻止歷史補取超出 1 月 1 日；以最低根數全部具備後的共同時刻開始評估，該時刻由資料可用性決定且事前固定。現有 GetBars/LoadMoreHistory 可自動取較早歷史，只有事後觀測仍不足以證明沒有超界下載。因此目前該有界方案同樣 BLOCKED，不能先執行再以拒絕結果代替存取治理。

## Broker M1 年度編排規格

1. 年度獨立目錄，固定 5.9.11 映像 digest、FxPro Demo USD 1:500、XAUUSD、10000 USD、既有 commission/spread 與風控。
2. 先驗證授權區間與原生日期解析，停用交易的 M15/M30 分別預熱 H4/H1/M15/M30/M1 到同一快取副本。預熱的任何行情取得須受到已核准的範圍限制。
3. 聯合預熱後封存完整 manifest 與 SHA-256，兩臂只讀掛載同一份封存，各自報告與日誌寫入獨立目錄。
4. 新增共同 R6 observer 僅安裝於臨時研究版 Control/Challenger。讀取每個 Bars 的最早及最晚已載入時間、數量，記錄首末 Tick，對所有已取得的封閉 H4/H1/M1 和訊號 Bars 依 UTC/OHLC/Volume 累積 FNV64。
5. 共用週期 H4/H1/M1 的數量、最後時間與指紋須相等。M15/M30 訊號指紋分別保存。FNV64 是觀測核對資訊，快取保管仍使用 SHA-256。
6. 完整觀測不代表未觀測到的伺服器預抓取已受限制。現有 opaque cache、CLI 連線與 Bars 觀測未能獨立證明下載範圍。缺此證據時保持 BLOCKED。
7. 保留四臂失敗隔離、首失敗階段、原生/容器退出、精確啟動、核心終止摘要、期末完成及逐筆成交時間檢查。完整策略年度回測尚未啟動。

R6 callback 驗收區分正常初始化與行情期間，不再以 CLI 退出 0 或報告存在推論成功。R5 只有最小 Algo 有 Tick，完整雙臂未觀測。R6 共同 observer 補足此缺口。回呼時段仍須對照明確時分參數與合法休市，不能把縮短區間當完整年度。

## 供給與績效定義盤點

V73 Universe 仍由 evaluate_v73_universe.py 獨立驗收 2016–2023 的 500 independent causal / 150 parent / 8 families 與一致性。M15/M30 Composite A/B 沒有啟用 Universe，不能代替其 Gate。

現有 V51-EVENT 提供 cid、setup、pattern、dir、tf、state、route、conflict、reason。V73EventIdentityKey 是事件去重來源，CORE-TERMINAL 為 family/stage/reason 彙總且僅 Universe 啟用時記錄。HCOG-OUTCOME 提供 id/setup/family/lane/net-R/features，CENSUS 提供 sumR/sumSqR/gpR/glR/wins。Session 與 Regime 尚未證明有逐候選共同鍵可供 SupplyCube 連接；本輪不新增失去來源對應的資料。量化應先以相同 event/setup 連接既有標籤與漏斗，再定位首個分歧。此處只盤點程式，未讀取鎖定年度結果。

v74_model_lib.metrics 的 MeanR 是 outcome r 算術平均，PF_R 是正 R 總和除以負 R 絕對總和，WR 為 r>0 比例，AvgRR 是平均正 R 除以平均負 R 絕對值，並非預定 TP/SL 比。無損失時程式用 999 sentinel，不能自動視為無限績效。其 Z=1.645，lcb_r 實作 mean-Z*sample_std/sqrt(n)，須由 Director 核對正式 LCB95 為單尾或雙尾定義。R6 不更改任何 Gate 或統計閾值。這些函式輸入是 outcome rows，只有經逐籃真實成交、去重與完整性核對才能聲稱 Basket WR 或 Basket MeanR。缺少逐籃初始風險、成本與成交對應時統一 NOT VERIFIED。

## 觸發及封鎖狀態

短窗工程觀測使用研究分支提交訊息 Run V73 R6 observation diagnostic。舊 Run V73 fixed DEV A/B 仍指向 R3 的 CSV 執行契約，不能用來宣稱 Broker 年度執行已恢復。Director 核准治理範圍、完成年度取數限制證據後，才能將正式觸發切換至上述 Broker M1 編排。R6 不要求新增 Open API 授權。

[Draft #33](https://github.com/rbhnm859/Ouroboros-Cloud-Build/pull/33)
