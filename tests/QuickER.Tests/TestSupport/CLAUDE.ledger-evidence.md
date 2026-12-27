# TestSupport の詳細：分岐の軸の台帳の証拠

「関係ない」「入れない」と答えた理由を、何で確かめたかの欄の決まり。どこまで確かめたかの欄（根拠の範囲）は `tests/QuickER.Tests/TestSupport/CLAUDE.branch-ledger.md`「根拠の範囲」。

## 否定の答えの証拠

根拠の範囲は、コードを読んだだけの答えでも全体を覆って書ける。
読み違えた答えが通ると、隣の枝の欠陥をその答えが隠すので、流した行を名指しさせる。

- 証拠を求めるのは、`StandardAxisArea.RequiresEvidence` が真の領域（今は同期の計画だけ）。求める答えは、関係ない答え・Accepted の入れない水準・Accepted の照らす範囲に入れない名前。書き方は `ProvedBy(行の名前)`。
- 証拠に使えるもの：
  - 実 DB の段を持つ期待の行・文だけを流す行・列の変更の総当たりの行。
  - 断られた同期で消える制約の行列の組（計画の文の並びと、書いたスクリプトについての答えに使う。DB が断るかの証拠には、文だけを流す行を使う）。
  - ソースの規則の Id（`ClaimEvidence.SourceRule`）。コードがその値を読まないことの答えに使う。
  - 網だけの期待の行は使えない。計画が何をするかを製品の計画自身に聞くので、同じ誤りをする。
- 行を名指しできない答えは Pending にし、流していない形を理由に書く。Pending と交差させる答えは証拠を持たない。
- 「外すと断られた行」が無い条件は、「通る」の側に入れず、断られうる側に置く。
- 証拠の無い既存の答えは、減るだけの写し `tests/QuickER.Tests/scope-baseline.json` の種類 unevidenced の行に在る間だけ通る。新しい答えと、理由を書き直した答え（指紋が変わる）は、証拠を書くか Pending にする。証拠を書いたら写しの行が当たらなくなって赤になるので、書き直しで落とす。
- 領域に `RequiresEvidence` を足すときは、いま在る答えの行を 1 回だけ手で写しへ足す（テストの出力の「写しに無い主張: unevidenced …」）。数を報告に書く。
- 照合は、名指した行の表を持つアセンブリが行う（行は Integration、規則は QuickER.Tests）。証拠に使える表は `BranchAxisLedgerTests` の `EvidenceTables` の一覧。
- ガード：`BranchAxisLedgerTests.Evidence_NamesRowsThatRan`・`BranchAxisLedgerGuardTests.Evidence_NamesSourceRules`・`RowBaselineDriftTests.ScopeBaselineDrift_ListsOnlyUnscopedClaims`。自己検査は `BranchAxisLedgerChecksTests.ClaimEvidence_ReportsMissingAndBrokenEvidence`。
