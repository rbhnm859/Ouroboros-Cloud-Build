# V73-R2 工程健康度報告

正式基底 `f786b90063a43a5a4dac35a86350ecd8e8b5d3cd`。稽核起點 `4b7e42e9acc906c53f348039d4a8161b3ae07b1e`。範圍為固定 2018、2020 DEV A/B、研究分支與 Draft #33。

## A–J 工程稽核

| 項目 | 初始證據與結果 | R2 修復或證據缺口 |
| --- | --- | --- |
| A 程式碼設計 | FAIL，P2。Harmonic fixture 在主檔查詢已搬至 ProtectedCore 的拒絕遙測。原腳本重現失敗，12 型態的正反例本身通過。 | 改在實際部分類別查詢。 |
| B 交易邏輯 | FAIL，P0。無持倉、掛單撤銷失敗時，Protected Core 可提早結束 Basket。 | Challenger 同時核對持倉和掛單。Broker 回呼及重試時序 NOT VERIFIED。 |
| C 架構依賴 | PASS，靜態檢查與受保護來源一致性。Opportunity Universe 與 Event-First 在固定 A/B 皆停用。 | 全部版本組合及未啟用路徑 NOT VERIFIED。 |
| D Harmonic 數學 | PASS，12 型態的合成正例、負例及靜態凍結契約。Pivot 右側不超過傳入的已收盤索引。 | 真實行情下的 Pivot 順序、單根同時成為高低 Pivot 的後續選擇，以及全部 Broker 價格正規化組合 NOT VERIFIED。 |
| E 多空鏡像 | PASS，12 組合成 XABCD 價格反射的比率及保護方向。 | 合成模型未呼叫 cTrader C# 交易 API。22 筆空單全虧的原產物及方向路由 NOT VERIFIED。 |
| F 多週期因果性 | PASS，靜態資料接線、Pivot 視窗與 TTL 單位。 | Challenger 新增 M1 名目收盤邊界檢查，保留 H4/H1/M30 檢查。實際同步、時區切換與歷史缺口 NOT VERIFIED。 |
| G 風控與回撤 | FAIL，P0。原 GitHub 日誌記載 2018 M15 DD 11.089423%，超過 10%。 | Equity 峰值以帳戶峰值為分母，入口與撤單檢查風控。已持倉管理有獨立退出契約。缺少成交、價格路徑、成本與風控快照，超標根因 NOT VERIFIED。 |
| H Runtime | FAIL，P0。原 run 的第一個失敗命令為 M30 啟動標記 grep。 | 保留精確時間框架驗收，先保存已觀測到的標記、Fatal 類型、暖機計數和退出狀態。真正缺標原因 NOT VERIFIED。 |
| I 回測與證據 | FAIL，P1。舊 Watchdog 只看兩欄，清理時吞掉 wait 結果。 | R2 等待原生退出、核對容器狀態、觀察區間、核心初始化及終止摘要、完整 JSON 與行情雜湊。合成故障與部分證據保存 PASS。 |
| J 證據缺口 | BLOCKED，原 Artifact 下載回傳 Forbidden。 | GitHub 日誌可核對 2018 control 淨損益 -990.14、PF .21、DD 11.089423%、Basket 17。Position 細項與原始資料來源不能獨立核驗。 |

## 資料流與交易生命週期

- `HarmonyBotV71.cs` 定義參數、型態、Pivot 與識別。標準型態採 XA、AB、BC、CD 的絕對長度。Protected Core 由已確認 D 建立既有 PRZ。Expansion 投影由 X/A/B/C 建立，D 用於驗證。
- `ProtectedCore.cs` 的 OnStart 設定 Bars、暖機、時區與 broker 事件。OnBar 依序更新風控、產生候選、處理 M1，OnTick 更新峰值與同步掛單、持倉及 Basket。候選經品質、Context 路由、PRZ、M1 確認、結構及 TTL 檢查、執行排序、單籃及 RR 預檢，才進入成交後保護與關閉。
- `Context.cs` 提供趨勢、Regime、分級與確認。固定配置有停用的可選 Gate，這些欄位仍可透過路由被使用。`Domain.cs` 管理候選、腿與 Basket 狀態。 `TelemetryMath.cs` 提供最後封閉索引、ATR、EMA、幾何與 Pip 轉換。`Safety.cs` 管理時段、日虧、峰值回撤、保護距離及失敗紀錄。
- `Resolution.cs` 管理 Expansion 影子結果及風險預算，`HcogResearch.cs` 與 `V73OpportunityUniverse.cs` 管理研究事件、重疊仲裁及遙測。Event-First 在固定兩組停用，因此本 A/B 不涵蓋該模式的成交表現。`V77Grid.cs` 不在本次研究啟用範圍。
- CLI wrapper 驗證 FxPro Demo USD 1:500，使用 XAUUSD、M1、同一組成本及資本設定。R2 編排先完成及封存每一臂，再比對年度資料 SHA-256 與裁決。Challenger 資料使用唯讀掛載。日志只封存允許的標記及數字欄位。

## 重大發現與重現

1. **P0，Runtime 缺證。** 原工作流程第 128 行附近的 `grep -F` 緊跟在 M30 Watchdog 後，CI 第 75–76 行時間序列顯示完成標記後立即以 1 退出。因果性分支本身以 56 退出。重現可用成功退出但只有 M15 標記的合成 M30 日誌。R2 驗收拒絕該結果並將預期、觀測、退出碼與部分報表寫入 diagnostic JSON。
2. **P0，失敗撤單失去重試。** `ProtectedCore.cs:1669–1692` 的取消後狀態只查持倉，`1710–1727` 中撤單失敗可留存 broker 掛單，而下一輪只挑活躍 Basket。重現條件是啟用取消理由、零同籃持倉、broker 回覆拒絕且仍有同籃掛單。R2 Challenger 保留其活躍性。待使用可控制的 broker 回應測試拒絕、重試成功、成交競態及單籃保護。
3. **P1，程序與報表完成競態。** `run_backtest.sh:44–73` 舊分支可在容器仍運行時看到兩欄，隨即清理並丟棄狀態。合成 Docker 測試讓同樣的報表在非零退出及逾時前出現。R2 明確啟用原生退出契約，另驗證容器狀態。普通共用 wrapper 呼叫仍採原行為。
4. **P2，測試訊號失真。** `validate_harmonic_fixtures.py` 舊版只掃主檔，實際遙測在 `ProtectedCore.cs:178`。修正來源檔路徑，未移除原斷言。

## M15 語義與風險邊界

- A 歷史命名：`_m15Bars`、`ProcessNewM15Close` 以及部分欄位名稱。B/C 執行語義：`Minute15`、15 分鐘候選 TTL、選擇器 `"M15"`。Challenger 使用實際 M30 Bars，候選 TTL 換算為 30 分鐘，保留標籤選中的多尺度演算法。候選年齡和 Pivot Lookback 仍是訊號 Bars，暖機依相同根數，對應更長的實際歷史。Family Window 由 M1 狀態遞增。
- B/C 停用路徑：`Resolution.cs:126,222–228,264,352,601`、`HcogResearch.cs:428,447,528,2221` 的 Expansion/HCOG M15 時限屬於其固定原生週期。本實驗不開啟該路徑，任何 M30 擴展需要獨立契約。
- D 啟動：暖機標記現在反映 M30 Challenger。原 2018 失敗的 cTrader log 已無法取得，尚無證據判定為唯讀資料寫入、啟動、暖機、資料不完整或程序提早退出其中任何一項。
- 風險 Gate、交易模式、成本、Broker、年度及初始資本保持原規格。DD Gate 的歷史失敗與事前風控程式行為分開判定。R2 改變報表接受契約及 Challenger 撤單、M1 邊界處理。舊 2018 control 可作歷史診斷，嚴格同契約的配對重用證據目前不足。

[原失敗 CI](https://github.com/rbhnm859/Ouroboros-Cloud-Build/actions/runs/48650591019/job/149524610543) · [原 Artifact](https://github.com/rbhnm859/Ouroboros-Cloud-Build/actions/runs/48650591019/artifacts/16456877759) · [Draft #33](https://github.com/rbhnm859/Ouroboros-Cloud-Build/pull/33)
