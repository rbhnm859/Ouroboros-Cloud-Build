# V73-R3 年度隔離與 Composite Architecture Challenger

## 資料與執行契約

每年 UTC 授權區間為當年 1 月 1 日 00:00 起至次年 1 月 1 日 00:00 前。保留原 1 月 2 日回測開始及 1 月 9 日策略評估開始。CLI 結束參數使用當年 12 月 31 日 23:59。Spotware 文件確認 UTC 時分格式，5.9.11 映像列出資料檔參數。官方文件及本次無帳戶 CLI 探查均未確立終點包含語義、CSV 暖機與 Broker 取數行為。

R3 將原 Broker M1 動態取數改為提議中的 Director 封存 M1 CSV。兩份快照全部通過驗證才允許第一臂啟動。輸入只接受分年、無標題的日期、時間、OHLC、Volume 七欄資料，前兩欄格式為 `YYYY.MM.DD,HH:MM`，時間為 UTC 且嚴格遞增。此 schema 是研究入口契約，與 5.9.11 的實際 CSV 相容性仍需確認。兩臂以各自的新工作目錄唯讀掛載同一 SHA-256 的 CSV，不共享可寫快取。結束後比對來源檔與目錄內容。啟動與終止觀測容許七天休市差異且不得跨年。逐筆核對報告成交時間與可辨識的回呼日期。無法解讀成交時間的報表不能通過。

Native CLI 的唯讀 CSV、端點包含、暖機補取、快取與其他行情來源隔離尚未進行有帳戶的診斷。啟用前，Director 必須取得小範圍執行期證據，涵蓋 UTC 終點、CSV 格式、暖機取數及不回退至伺服器行情，並確認同一成本與帳戶契約。若 CLI 仍讀取外部行情，維持關閉，另行審查可防止取數的隔離方案。只有通過該審查才應設定 `V73_DEV_ISOLATION_APPROVAL=V73_MTF_R3`。所有日期與資料變更使 R2 結果僅可作歷史診斷。

## 四臂與裁決

每臂有獨立目錄、程序退出與驗收診斷。普通程序或驗收失敗會繼續下一臂。來源驗證失敗、快照變更、觀測到跨年資料、帳戶不合規或重大執行錯誤會停止後續臂並標為 BLOCKED。最終須四臂通過且同年度雜湊一致才能比較績效。Wrapper 的原始輸出留在臨時目錄，產物只上傳白名單欄位。

## 實際變因與安全基準

- 對照仍使用 H4/H1/M15/M1。Challenger 將日內 Bars 與型態 ATR 換成 M30，保留多尺度路徑的既有選擇字串。
- Challenger 將 ATR Ratio、ATR Percentile 與 Efficiency 移往 H1，沿用 H4/H1 趨勢來源。
- Challenger 候選的 30 分鐘 TTL、訊號 Bars 的候選年齡、Pivot Lookback、暖機根數，改變實際時間跨度。M1 Family Window 維持原單位。
- Challenger 增加 H4/H1/M30/M1 已收盤時刻檢查與 M30 啟動遙測，並在撤單失敗且尚有掛單時保留 Basket 活躍。
- 兩臂共用 R3 的資料、日期、原生退出、報表與資料封存契約，沿用 FxPro Demo USD 1:500、成本、資本與風控門檻。
- 此配對只能評估整套變更。為減少混淆，建議下一個獨立設計提案把撤單重試與通用收盤檢查放入雙臂共同的隔離研究基底，並以拒單、重試、成交競態和 M1 邊界案例驗收。此次維持既有 Algo 差異，行為變更待 Director 核准。

## Director 觸發

核准執行契約後，在同一 repository 的 Actions 保存僅含 `XAUUSD-M1-2018.csv` 和 `XAUUSD-M1-2020.csv` 的 `v73-approved-dev-m1` Artifact。配置 `V73_DEV_SNAPSHOT_RUN` 為該 Run ID，`V73_DEV_M1_SHA_2018` 與 `V73_DEV_M1_SHA_2020` 為核准檔案的 SHA-256 小寫值，並設定上述隔離核准變數。由 Codex 在研究分支推送訊息完全等於 `Run V73 fixed DEV A/B` 的空提交。普通 push 只編譯。無核准或核准快照的 run 會在 cTrader 啟動前停止。V74 Gate 與四項否決繼續依原契約。

[Spotware CLI 參數](https://github.com/spotware/CLI-references#backtest) · [Draft PR #33](https://github.com/rbhnm859/Ouroboros-Cloud-Build/pull/33)
