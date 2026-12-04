# FR4 — 10,000 組故障注入與正式取代阻塞條件

這是正式 PR #31 下的研究型修復；不是新獨立交易專案、不是 V74 的年度 Alpha 驗收、不是 10,000 輪 GitHub Actions 或實盤回測。

## 經獨立實測的缺陷與修復
1. 決策同一時間戳上的報價缺乏事件次序證據：現在只能由 strictly later 報價入場，不宣稱同刻成交。
2. deadline 之後的報價曾可被誤分類為 TP_FIRST：現在強制時間平倉優先；若停損/停利與時間平倉同刻，標記 AMBIGUOUS。
3. 原模型欠缺連續交易的 10% 最大回撤停損熔斷：現在統計 peak equity 並阻止超出最大回撤後繼續研究交易。
4. 同一時間戳先平倉後建倉無券商確認順序：現在 DEFER。

## 驗證範圍
- 31 個新舊 FR3 實體案例；本次新增 5 項故障回歸。
- 固定 seed=740410，10,000 個合成情境，12 類保守斷言，覆蓋 12 家族與 DAY/WEEK 變化。CI 不得跳過測試；完整 JSON 結果寫入 Actions 日誌。
- C# .NET Release 編譯與 .algo 存在檢查是既有架構編譯證據，但 Python FR4 模組**沒有**被接入正式 cTrader 交易路徑，不能冒用為整合編譯或實際券商成交證明。

## 推廣／合併硬阻塞
- Broker execution parity：必須有可復現的 FxPro cTrader API 研究執行回報、成交價差、交易時段、夏令時間、實際商品規格及單事件身份驗證，並實證 cTrader 與研究選擇/成交/風控等價。
- Data governance：前向 Bid/Ask 資料源、版本化 SHA256、來源依賴/截斷/缺口、不可偷看 OOF 的時序切割；2016–2020 舊 V2 報價包仍隔離，不可宣稱符合 V4 前向執行規範。
- V74 Gate：2021、2022、2023 每年均 N>=250、MeanR>=.90、PF_R>=3.30、WR>=70%、AvgRR>=2.30、LCB95>0。未實測=NOT VERIFIED。
- 獨立 Risk／Model Validation／Red Team／Data Governance 四大否決權必須全部 PASS。保留 DD<=10%、basket<=5%、MaxActiveBasket=1、NetRR>=2，不做 Martingale／DCA／Hedging／stop widening／Grid。
- 未通過不得合併、不得覆蓋正式核心、不得部署、不得實盤。
- 推廣後也先作 shadow-mode/canary 並保留原始已驗證核心及單一 rollback；禁止無條件整體替換。
