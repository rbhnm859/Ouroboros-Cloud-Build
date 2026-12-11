# 一次性因果架構改革前置判定

結論 BLOCKED。尚無可核驗的合法 DEV 原始快照及配對 outcome/action rows，不能計算聯合可行性，也不能判定上界足夠或不足。第一個已確認限制為證據保管，交易供給或模型的第一個瓶頸均為 NOT VERIFIED。固定研究比較基準為 c46b63503aa1a99d166137e2deac7056a556c2d5。

## 實際尋回結果

原 V73_RESEARCH_CUSTODY.json 要求同位元組恢復，禁止重新取得行情代替。Run 36820229028 的 API 回傳 total_count=0。固定 R18 Run 37824462498 僅餘 SEMANTIC-VERDICT，五個年度原始 ZIP 已不在該 run。Repository release 列表為空。本機 R12–R15 ZIP 目錄只有彙總、模型及契約，未發現年度原始 outcome logs；沒有讀取其中鎖定年度績效。

較晚的 Run 41220758205 有五份 2016–2020 DEV semantic Artifact，但來源 HEAD 17a224cefe6d13f7603d01f62796e0c858f5b009 與 feasibility_certificate 固定的 61a164b453ca3e65b1670050ea2dd30ec7b5592d 不同。2018 下載端點在本環境回傳 Forbidden。其登記封存 SHA-256 為 1d31211596c10449651c6be3e5675a66c0b11b0cfd42369b6961c7d7b874bc33，與固定 2018 SHA-256 578c95a7066c5167b0fe73aff5155125ec4346773ba7e0eb85cc836f5b29091e 不同，不能直接通過既有證書。

## 既有模組能證明的範圍

feasibility_certificate.py 已實作封存雜湊、DEV custody、重複 action、買賣幾何、成本、事件去重及必要 N/獲利事件數檢查。其證書明確忽略單籃重疊，不能直接當作可執行聯合上界。v74_r18_oracle_bound.py 已有 event best-route、固定因果 route 和分層診斷，但 Oracle admission 本身使用未來結果，不能等同時序隔離的可部署政策。

待恢復的最小輸入是同來源的 DEV 原始快照、action supply、R18 outcome、時間可用性及成本欄位，並驗證原封存 SHA-256 和 source/custody。只有這些通過，才可依原事件鍵計算 A，再處理原生 Bid/Ask、成本、有效期限及時間衝突計算 B，最後使用時間隔離的預測產生 C。分別最大化單一指標並不能證明 N≥250、正獲利事件≥175、MeanR≥.90、PF_R≥3.30、AvgRR≥2.30 同時成立。

## 工程決定與後續單一入口

保留已驗證的 R6 比較基準與 PR #33。證據不足時不建立策略 Challenger、不改動 Protected Core、Event-First 分支、Gate 或交易行為。也未啟動 Release Build、年度策略回測或新 CI，避免把無資料證書的失敗重跑成工程循環。

唯一需要恢復的入口為原 DEV 保管包及 outcome/action rows 的合法副本。若 Director 可透過其現有下載路徑取得較晚的 DEV Artifact，仍須先核實內部來源與舊快照的等同性；僅解決 Forbidden 不代表資料等同性通過。原包不可恢復時，需要 Director/Data Governance 明確決定是否建立新的研究資料契約。新資料不可以原始快照名義使用。

沒有執行新策略測試，因為沒有策略變更或合法研究資料。此次只提交可核對的前置判定與尋回證據；回滾為回到研究基準 c46b63503aa1a99d166137e2deac7056a556c2d5。

[原快照 Run](https://github.com/rbhnm859/Ouroboros-Cloud-Build/actions/runs/36820229028) · [固定 R18 Run](https://github.com/rbhnm859/Ouroboros-Cloud-Build/actions/runs/37824462498) · [DEV 替代來源](https://github.com/rbhnm859/Ouroboros-Cloud-Build/actions/runs/41220758205)
