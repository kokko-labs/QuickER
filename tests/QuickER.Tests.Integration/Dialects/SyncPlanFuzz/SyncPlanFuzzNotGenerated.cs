using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// 同期計画の総当たりの生成器（<c>SyncPlanFuzzGenerator</c>）が作らない形の宣言。総当たりと能力の組の網が同じ生成器の入力を使う
/// （QuickER.Tests にもリンクで入るので、Integration の型を cref でも参照しない）
/// </summary>
/// <remarks>
/// 純粋なデータ（Engines の型と BCL だけを参照する）。QuickER.Tests にも Compile のリンクで入り、受け持つ守りが照合される。
/// </remarks>
internal static class SyncPlanFuzzNotGenerated
{
    private const string Expectations = "`table:SyncPlanExpectations`";

    /// <summary>
    /// 断られるとみなす文（等級 Presumed）を前寄せする判定の根拠の範囲（確かめたのは、SQLite のどの組も断らないこと・3 方言の測った組の答え・
    /// 断られるとみなす文が 1 つ以下なら、必ず断られる文を先に選び、前寄せした文が先頭で通っても判定の知る断られる文が後ろに残らないこと・
    /// 2 つ以上なら、前寄せしなかった文の前で外して後ろで付け直す制約を名指しすること）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 製品は分からない型の組（<c>ForeignKeyTypeVerdict.Unknown</c>）を断られるとみなす文に数え、必ず断られる文が無いときだけ前寄せする。
    /// 断られるとみなす文が 1 つ以下なら、その文が先頭で通っても、判定の知るほかの断られる文は無い（あれば必ず断られる文として先に選ばれる）。
    /// 確かめたのは期待の行 <c>plan-move-first-measured-refusal-behind-*-oracle</c>（実 Oracle）・<c>plan-move-first-grade-*</c>（網）と、
    /// MySQL の子の端の行 <c>plan-move-first-child-side-*-mysql</c>（実 MySQL。DB が受ける形で前寄せしても何も消えない）。
    /// MySQL は列の変更で外部キーを外し直す方言なので、型の組の答えは製品の計画で読まれない（測った組の答えは測った事実と一致する）。
    /// </para>
    /// <para>
    /// 断られるとみなす文が 2 つ以上あり、必ず断られる文が無い計画では、最初の 1 つを前寄せし、ほかの断られるとみなす文の前で外して後ろで
    /// 付け直す制約を <c>ConstraintRebuildAroundPresumedRefusal</c> で名指しする（前寄せが必ず断られる文なら、同期は先頭で断られて何も
    /// 適用されないので名指ししない）。前寄せする文と同じキー・同じ列に触る制約を外す文は、付け直しの無い利用者の選んだ削除だけなら連れて
    /// 移し、ほかがあれば前寄せせずに名指しする（期待の行 <c>plan-move-first-prerequisite-*</c>）。確かめたのは期待の行 <c>plan-name-around-presumed-refusal-*</c>（網と実 Oracle・実 MySQL。Oracle の
    /// 測っていない型の組 2 つ・MySQL の子の端のキーの削除 2 つ・必ず断られる文を前寄せした対照・1 つだけの対照）。SQL Server・PostgreSQL は
    /// DDL をトランザクションで流し前寄せを作らないので、どの値でも失敗は巻き戻る。生成器はこの形を作らない（Pending は生成器の水準の空き）。
    /// </para>
    /// </remarks>
    private static readonly EvidenceScope UnmeasuredForeignKeyTypeScope = new(
        [
            ScopeBox.Of(
                ("dialect", ["sqlite", "sqlserver", "postgresql", "mysql", "oracle"]),
                ("type-family", ["measured", "unmeasured"]),
                ("position", ["parent", "child"]),
                ("presumed", ["at-most-one", "two-or-more"])
            ),
        ],
        []
    );

    /// <summary>
    /// 論理の制約を生成器で作らない判断の根拠の範囲（確かめたのは、5 方言の差分の入口で、論理の外部キー・一意制約が追加にならないこと、
    /// DB に制約の無い列・同じ列・名前だけ合う別の列のそれぞれで削除の出方が決まること、作り直しは残ること）
    /// </summary>
    /// <remarks>
    /// 計画器は論理の印を読まない（Provider の中で印を読むのは差分の入口・取込のマージ・構造の指紋だけ＝ソースの規則 <c>logical-constraint-reads</c>）。
    /// 期待の行 <c>logical-constraint*</c> が網と 5 方言の実 DB で流す。型の系統・位置・断られるとみなす文の数は計画器の側の次元で、
    /// 計画器は論理の制約を除いた図と同じ入力を受けるので、どの値でも主張は同じになる（覆わない箱は無い）。
    /// </remarks>
    private static readonly EvidenceScope LogicalConstraintScope = new(
        [
            ScopeBox.Of(
                ("dialect", ["sqlite", "sqlserver", "postgresql", "mysql", "oracle"]),
                ("type-family", ["measured", "unmeasured"]),
                ("position", ["parent", "child"]),
                ("presumed", ["at-most-one", "two-or-more"])
            ),
        ],
        []
    );

    /// <summary>
    /// 外部キー・一意制約の外す側と作る側の組の形のうち、生成器で作らない形の根拠の範囲（確かめたのは、期待の行
    /// <c>plan-fk-replacement-*</c>・<c>plan-unique-replacement-*</c> の 5 方言の網と実 DB の段）
    /// </summary>
    /// <remarks>
    /// 2 つの規則（<c>ExcludeSplitForeignKeyReplacements</c>・<c>ExcludeRemovalsLosingPromisedKeys</c>）は、選んだ項目の表と列の名前・計画に
    /// 残ったか・同期の後のキーだけを読む。型の系統・外部キーの端・断られるとみなす文の数は読まないので、どの値でも主張は同じになる
    /// （覆わない箱は無い）。
    /// </remarks>
    private static readonly EvidenceScope ReplacementFormScope = new(
        [
            ScopeBox.Of(
                ("dialect", ["sqlite", "sqlserver", "postgresql", "mysql", "oracle"]),
                ("type-family", ["measured", "unmeasured"]),
                ("position", ["parent", "child"]),
                ("presumed", ["at-most-one", "two-or-more"])
            ),
        ],
        []
    );

    /// <summary>接続先の設定で変わる型の長さの上限を、生成器で作らない形の根拠の範囲</summary>
    /// <remarks>
    /// 上限を設定で変えられるのは Oracle だけ（<c>MAX_STRING_SIZE</c>）。型の証明は列の旧と新の型だけを読み、外部キーの端・断られるとみなす文の
    /// 数は読まないので、どの値でも主張は同じになる（覆わない箱は無い）。
    /// </remarks>
    private static readonly EvidenceScope TypeLimitSettingScope = EvidenceScope.All(
        ScopeBox.Of(
            ("dialect", ["sqlite", "sqlserver", "postgresql", "mysql", "oracle"]),
            ("type-family", ["measured", "unmeasured"]),
            ("position", ["parent", "child"]),
            ("presumed", ["at-most-one", "two-or-more"])
        )
    );

    /// <summary>同じ定義の制約が 2 本ある DB を、途中で止めた同期の水準で作らない形の根拠の範囲</summary>
    /// <remarks>
    /// Oracle が 2 本目を断るか（ORA-02275・ORA-02261）は表と列の組だけで決まり、SQLite の同期が途中の状態を残さないことは計画の中身に
    /// 依らない。型の系統・外部キーの端・断られるとみなす文の数は読まないので、どの値でも主張は同じになる（覆わない箱は無い）。
    /// SQL Server・PostgreSQL・MySQL は <c>SyncFailureRelation.RunWithDuplicates</c> が作る。
    /// </remarks>
    private static readonly EvidenceScope DuplicateConstraintScope = EvidenceScope.All(
        ScopeBox.Of(
            ("dialect", ["sqlite", "sqlserver", "postgresql", "mysql", "oracle"]),
            ("type-family", ["measured", "unmeasured"]),
            ("position", ["parent", "child"]),
            ("presumed", ["at-most-one", "two-or-more"])
        )
    );

    /// <summary>
    /// MySQL が受ける型の組の外部キーを生成器で作らない判断の根拠の範囲（確かめたのは、足す文を 5 方言の実 DB で流す期待の行
    /// <c>realdb-fk-add-with-type-difference</c> と、測った組の答えの全部を製品の宣言と照らす表。組の答えは両端の型だけで決まり、
    /// 親と子のどちらの端か・断られる文の数に依らない）
    /// </summary>
    private static readonly EvidenceScope AcceptedTypeDifferenceScope = EvidenceScope.All(
        ScopeBox.Of(
            ("dialect", ["sqlite", "sqlserver", "postgresql", "mysql", "oracle"]),
            ("type-family", ["measured", "unmeasured"]),
            ("position", ["parent", "child"]),
            ("presumed", ["at-most-one", "two-or-more"])
        )
    );

    /// <summary>宣言</summary>
    public static NotGeneratedDeclaration Declaration { get; } =
        new(
            "SyncPlanFuzzGenerator",
            [
                ProtectionNames.EnginePart(EngineIds.SyncPlan, "Fuzz"),
                ProtectionNames.EnginePart(EngineIds.SyncPlan, "CapabilityNet"),
            ],
            [
                NotGenerated.Accepted(
                    "sqlite-descriptions",
                    "SQLite の表と列の説明",
                    "SQLite は説明を保存しない（製品の事実＝SupportsDescriptions が偽）。説明の扱いは方言の DDL の表が受け持つ",
                    "`Dialect/DdlText`（行 `ddl-description-*`）"
                ),
                NotGenerated.Accepted(
                    "sqlite-column-defaults",
                    "SQLite の既定値のある列",
                    "SQLite は ALTER で既定値を足せず、図は既定値を持たない（生成器は DDL の後に生の SQL で既定値を足すので、SQLite では作れない）。再構築が既定値を落とすことは警告で告げる",
                    "`TableRebuildAttributeDetectorTests`・"
                        + Expectations
                        + " の行 `realdb-rebuild-*`"
                ),
                NotGenerated.Accepted(
                    "identity-columns",
                    "採番列（DB が値を作る列）",
                    "差分（SchemaDiffService）と計画（SyncPlanner）は採番列で分岐しない。採番列で分岐するのは DDL・同期スクリプトの注記で、方言の DDL の表が受け持つ",
                    "`Dialect/DdlText`（行 `sync-*-identity-column-*`）"
                ),
                NotGenerated.Accepted(
                    "sqlserver-referential-actions",
                    "SQL Server の CASCADE・SET NULL・SET DEFAULT の外部キーと参照アクションの変更",
                    "SQL Server は循環・複数経路の連鎖を CREATE で断り、生成器は連鎖を避ける作り方を持たないので NO ACTION だけを使う（SyncPlanFuzzDialect.AllowCascade）。参照アクションの変更は、独立した親子に手で書いた網羅の行が選び方 5 通りで受け持つ",
                    "`SyncPlan/Fuzz`（手で書いた SQL Server の参照アクションの網羅の行）"
                ),
                NotGenerated.Accepted(
                    "mysql-non-standard-key-foreign-key",
                    "MySQL の先頭の列だけを参照する外部キー（非標準キー）",
                    "MySQL 8.4 の既定（restrict_fk_on_non_standard_key=ON）は非標準キーへの外部キーを作らせない（DB の事実）。計画の分岐（CanSupportForeignKey の先頭の列）は mysql の能力で流す期待の行が受け持つ",
                    Expectations
                        + " の行 `plan-implicit-unique-drop-warns-for-fk-on-its-leading-columns-mysql-like` / `plan-implicit-fk-pk-change-onto-referenced-prefix-of-dropped-unique-rebuilds-fk-mysql-like`"
                ),
                NotGenerated
                    .Accepted(
                        "mysql-accepted-foreign-key-type-differences",
                        "MySQL の、製品の宣言では並べられないが DB が受ける型の組（精度・スケールの違う小数どうし・char と varchar）の外部キー",
                        "足す文はこの組を受けるので静的な規則 R8 は何も予言せず、MySQL は外部キーを張ったまま列の型を変える文を断る（1832）ので R7 にも届かない。"
                            + "精度の違う小数は値のある子の行だけが断られ、行の宣言（R10）の受け持ちになる。判定役と製品の答えは測った組の表が全部の組で照らし、"
                            + "DB の答えは期待の行が直接の問い合わせで照らす",
                        "`SyncPlanFuzzOracleTests.RefusesForeignKeyTypes_FollowsMeasuredFacts`・"
                            + Expectations
                            + " の行 `realdb-fk-add-with-type-difference`"
                    )
                    .Within(AcceptedTypeDifferenceScope),
                NotGenerated.Accepted(
                    "oracle-kind-change-with-rows",
                    "Oracle の行のある列の型の種類の変更",
                    "Oracle は行のある列の型の種類を変えられない（ORA-01439）。生成器は変える列と揃える相手の値が全部 NULL か行 0 のときだけ種類を変える",
                    Expectations + " の行 `realdb-oracle-column-alter-non-empty-to-number-fails`"
                ),
                NotGenerated.Accepted(
                    "name-forms",
                    "SQLite のドットを含む表名・前後の空白・非 ASCII の名前・上限ちょうどの列名と制約名",
                    "名前の形の網羅は名前の総当たり（DDL の往復）が受け持ち、利用者の付けた名前は縮めずに入口で断る（総当たりで作ると失敗が名前の入口の拒否だけになる）。"
                        + "前後の空白・大文字小文字だけ違う双子の列と、SQLite の計画の段のビュー・トリガー・索引の判定との組は、軸の積の期待の行が受け持つ",
                    "`Name/DdlRoundTrip`・"
                        + Expectations
                        + " の行 `plan-dotted-table-name-warns-only-where-declared` / `realdb-grid-name-form-*` / `realdb-grid-case-twin-table-trigger-*`"
                ),
                NotGenerated.Accepted(
                    "rename-table-keeping-unique-name",
                    "表の改名（大小以外）で古い表の一意制約の名前を引き継ぎ、古い表の削除と新しい表の追加を両方選ぶ",
                    "成否はセクションの順（表の削除を追加より前）だけで決まり、決まった形の行が 5 方言の実 DB で受け持つ。古い表の削除を選ばない形は計画が表の追加を外して名指しする分岐で、生成器の水準 new-table-takes-released-name と期待の行が受け持つ",
                    Expectations
                        + " の行 `realdb-rename-table-keeping-unique-name-drops-old-table-first` / `realdb-name-collision-new-table-keeps-unique-name-of-old-table-default-selection`"
                ),
                NotGenerated.Accepted(
                    "import-discarded-content",
                    "SQLite の取込が捨てる物（欠けた表への外部キーを除く）・再構築で落ちる属性",
                    "DB は QuickER の DDL で作るので、取込が捨てる物を持たない（除外の連鎖の水準だけが、欠けた表への外部キーの列を生の文で足す）。捨てた物のある表の再構築は決まった形の行が受け持つ",
                    Expectations + " の行 `realdb-rebuild-skipped-when-import-discarded-*`"
                ),
                NotGenerated.Accepted(
                    "sqlite-external-collations-functions",
                    "SQLite の DB の外で登録した照合順序・関数を使う索引・制約・生成列",
                    "DB は QuickER の DDL と素の接続で作るので、アプリが登録した照合順序・関数を使う物を作れない（DB の事実）。作り直しの除外は決まった形の行が受け持ち、"
                        + "写しの DB に原文で置けない表（列の COLLATE・CHECK・STORED の生成列）× 同じ表の索引・依存の物は軸の積の期待の行が受け持つ",
                    Expectations + " の行 `realdb-external-*` / `realdb-grid-uncopyable-*`"
                ),
                NotGenerated.Pending(
                    "sqlite-fk-added-to-external-collation-parent-with-parent-rebuild",
                    "SQLite で、親のキーが DB の外の照合順序を使う親の表を同じ同期で作り直し、その親のキーへ外部キーを足す同期",
                    "（未起動）SQLite の作り直す親への外部キー",
                    "作り直しは列の COLLATE を落とすので、同期の後は外部キーを検査でき、本当は足せる。計画の規則は親の表を作り直すかを読まずに外す（保守側（除外））。"
                        + "作り直す表は除外の周の先回りの答えで単調でないので、規則がそれを読むと周の単調な並びに置けない。生成器は DB の外の照合順序を作れないので水準では埋まらない",
                    Expectations
                        + " の行 `realdb-fk-to-external-collation-parent-pk-with-parent-rebuild-is-excluded-and-named`"
                ),
                NotGenerated.Pending(
                    "sqlite-trigger-writing-generated-function-table",
                    "DB の外の関数の生成列を持つ表へ書くトリガーと、そのトリガーが使う列の削除",
                    "（未起動）",
                    "計画の段は原文で写せない表の上のトリガーを判定せず、実行器の前後の比較も QuickER の接続でその表への書き込みの準備が同期の前から断られて「前から壊れている」と数えるので、"
                        + "トリガーを壊したままコミットする（今の振る舞いを期待の行が固定する）。生成器は DB の外の関数を作れないので水準では埋まらない",
                    Expectations
                        + " の行 `realdb-grid-uncopyable-stored-generated-function-trigger-drop-read-column`"
                ),
                NotGenerated.Pending(
                    "sqlite-rebuild-dropping-collation-relied-on-by-trigger",
                    "照合順序つきのキーを的にする UPSERT のトリガー（的に COLLATE を書く）の表の、列の名前の集合を変えない作り直し（型の変更・列の追加と型の変更・"
                        + "周の後に足す暗黙の外部キーの削除による作り直し）",
                    "（未起動）",
                    "作り直しは図に無い列の照合順序を落とすのでトリガーが壊れるが、計画の段の判定は列の名前の集合を変える項目だけを外し、暗黙の外部キーの削除だけで作り直す表は作り直すと数えないので、"
                        + "作り直しは流れて実行器の前後の比較が巻き戻して名指しする。生成器は照合順序の列も UPSERT のトリガーも作らないので水準では埋まらない",
                    Expectations
                        + " の行 `realdb-grid-upsert-key-*-type-change-other-column-*` / `realdb-grid-vanishing-fk-rebuild-add-column-target-with-collate-rolls-back`"
                ),
                NotGenerated.Pending(
                    "mysql-auto-increment-support-rebuilt",
                    "MySQL で、主キーでない採番の列（AUTO_INCREMENT。serial で作った列を含む）を支えるただ 1 つの一意制約の作り直し（列を足す・並べ替える）",
                    "（未起動）MySQL の採番の列を支えるキーの作り直し",
                    "一意制約を外す文だけを先に流すと、採番の列で始まる索引が無くなるので DB が 1075 で断る。計画は前もって名指ししない。"
                        + "同じ同期が外部キーを外して付け直すなら（参照動作の変更・両端の型の変更）、先に外した外部キーが消えたまま残る。"
                        + "外す文と付ける文を 1 つの ALTER TABLE にまとめれば通る（MySQL 8.4 の実測）。DB は QuickER の DDL で作り、生成器は採番の列を作らないので水準では埋まらない",
                    Expectations
                        + " の行 `realdb-mysql-auto-increment-support-rebuilt-unique-fails`"
                ),
                NotGenerated.Pending(
                    "computed-dropped-while-source-type-changes",
                    "計算列を消し、式が読んでいた列の型を同じ同期で変える",
                    "（未起動）列の変更の段より後の、計算列の削除",
                    "列の変更の段は列の削除の段より前にあるので、計算列が残っている間に式が読む列の型を変え、SQL Server・PostgreSQL・Oracle が断る。"
                        + "計算列の削除だけを先に反映すれば、次の同期で型を変えられる。生成器の計算列は式の読む列を持たない図から作るので水準では埋まらない",
                    Expectations + " の行 `realdb-computed-dropped-while-source-type-changes`"
                ),
                NotGenerated
                    .Pending(
                        "unmeasured-fk-type-pair-moved-first",
                        "断られるとみなす文（測っていない系統の型の組の列の変更・結びの事実の無いキーの削除・MySQL の子の端のキーの削除）が 2 つ以上あり、必ず断られる文が無い計画",
                        "（未起動）前寄せの推定の名指し",
                        "製品の宣言 IncompatibleForeignKeyTypeVerdict は測っていない系統の組を分からない（Unknown）と答え、前寄せの判定はその変更を断られるとみなす文に数えて、"
                            + "必ず断られる文が無いときだけ文の並びの順に最初の 1 つを先頭へ移し、ほかの断られるとみなす文の前で外して後ろで付け直す制約を ConstraintRebuildAroundPresumedRefusal で名指しする"
                            + "（6 回目の効果測定の 6PE1 の残り）。名指しは期待の行が網と実 Oracle・実 MySQL で確かめるが、判定役 R7 は測った事実だけを予言するので網の M1・D9 は Oracle の測っていない型の組の形を見ず（MySQL の子の端は R3 が予言して D9 が見る）、"
                            + "生成器も測っていない系統の DivergentEnds・子の端のキーの削除 2 つを作らない。形の行の水準に足すと、乱数の種の側でも名指しの漏れを網が数える。"
                            + "台帳 m4-pe2 の宣言 IncompatibleForeignKeyTypeVerdict が名指す",
                        "`SyncPlanFuzzOracleTests.ProductDeclaration_FollowsMeasurementsAndLeavesUnmeasuredUnknown`・"
                            + Expectations
                            + " の行 `plan-name-around-presumed-refusal-*`"
                    )
                    .Within(UnmeasuredForeignKeyTypeScope),
                NotGenerated.Accepted(
                    "duplicate-unique-column-sets",
                    "Oracle の同じ列の並びの一意制約 2 つ（ORA-02261）・SQLite の同じ列の並びの一意制約 2 つ（DB が 1 つの索引にまとめる）",
                    "目標の図を DB が持てない形にしない（Oracle は ORA-02261 で断り、SQLite は 1 つの索引にまとめるので取り込むと 1 つになる）。"
                        + "列の並びだけが違う双子は 5 方言とも持てる（実測：Oracle 23 は UNIQUE (a, b) と UNIQUE (b, a) を同じ表に作れた）ので宣言の外で、"
                        + "一意制約の列の並びの水準（13 本目の乱数の列＝必須の形 reordered-unique-twin-add・unique-reorder-unnamed・unique-reordered-from-pk）が作り、"
                        + "SQLite の名前の無い並び違いの双子は期待の行 plan-uq-unnamed-twin-* が受ける",
                    Expectations
                        + " の行 `realdb-uq-unnamed-twin-same-order-is-imported-as-one-sqlite`"
                ),
                NotGenerated
                    .Accepted(
                        "duplicate-constraints-in-stopped-sync",
                        "途中で止めた同期（関係 N5）の「同じ定義が 2 本」の水準のうち、Oracle の同じ定義の外部キー 2 本（ORA-02275）・同じ列の並びの一意制約 2 つ（ORA-02261）と、SQLite の計画",
                        "Oracle の DB は同じ定義（子の表・親の表・列の組）の外部キーも、同じ列の並びの一意制約も 2 本持てない。SQLite の計画は表の作り直しで、"
                            + "1 つのトランザクションの始めか終わりでしか止まらないので、同じ定義の 1 本だけが外れた位置が無い。"
                            + "ほかの 3 方言は、生成器のケースの DB と図の両方へ名前だけ違う写しを足して作る",
                        NotGenerated.Unguarded
                    )
                    .Within(DuplicateConstraintScope),
                NotGenerated.Accepted(
                    "duplicate-unnamed-unique-constraints",
                    "同じ列の並びの名前の無い一意制約 2 つ",
                    "名前の無い 2 つは同じ合成名になり、製品の入口（GUI・ツール）はこの図を作らない。同じ並びにもう一意制約があれば名前を付ける",
                    NotGenerated.Unguarded
                ),
                NotGenerated
                    .Accepted(
                        "logical-constraints",
                        "DB に作らない論理の外部キー・一意制約（IsLogical）",
                        "差分の入口（SchemaDiffService.Compute）が論理の制約を図から取り除き、同じ列の DB の制約の純粋な削除だけを外すので、"
                            + "計画器（SyncPlanner 以降）は論理の印を読まず、論理の制約を除いた図と、その削除を選ばなかった計画と同じ入力を受ける。"
                            + "生成器で作っても計画器の分岐は増えない（入口の取り除きと削除の抑止は 5 方言の期待の行が受け持つ）",
                        Expectations + " の行 `logical-constraint*`"
                    )
                    .Within(LogicalConstraintScope),
                NotGenerated.Accepted(
                    "live-computed-to-plain",
                    "DB の計算列を図で普通の列に戻す",
                    "差分の 1 つの分岐で、決まった形の行で足りる",
                    Expectations + " の行 `diff-live-only-computed-column-*`"
                ),
                NotGenerated.Accepted(
                    "live-foreign-key-cycles",
                    "DB 側の表どうしの外部キーの循環",
                    "外部キーは前の表の主キーだけを参照する。計画に循環専用の分岐は無い",
                    NotGenerated.Unguarded
                ),
                NotGenerated.Accepted(
                    "unique-column-kinds",
                    "一意制約の列が日時・バイト列、足す一意制約の列が小数",
                    "日時・バイト列を混ぜる目的は型の変更と綴りで、一意制約の形として足すものが無い。計画は一意制約の列の型で分岐しない",
                    NotGenerated.Unguarded
                ),
                NotGenerated.Accepted(
                    "overlapping-column-changes",
                    "同じ列に主キーから外す・NULL 許容化・型の変更が重なる",
                    "乱数の偶然でだけ出る組で、依存の並びは決まった形の行が受け持つ",
                    Expectations + " の行 `plan-dependency-*`"
                ),
                NotGenerated
                    .Accepted(
                        "fk-replacement-composite-and-key-loss",
                        "名前を変える外部キー（必須の形 fk-replacement）のうち、組の片方が計画から外れてもう片方も外す形・複合の列の組・SET NULL の子の列の NOT NULL 化・親のキーが無くなる形",
                        "組は列の組の集合だけで決め、作る側がどの規則で外れたかと残した外部キーを DB が断るかを読まない。決まった形の行で足りる",
                        Expectations + " の行 `plan-fk-replacement-*`"
                    )
                    .Within(ReplacementFormScope),
                NotGenerated
                    .Accepted(
                        "unique-replacement-withdrawn-rebuild-and-references",
                        "一意制約の名前をずらす変更（必須の形 unique-replacement）のうち、作る側が計画から外れて外す側も外す形・外す側か作る側を外部キーが参照する形・計画器が作り直しを取り下げて作る側が無くなる形・同じ列の一意制約と主キーを両方とも別の列へ移す形・外した主キーの変更をほかの項目が前提にする形",
                        "規則は作るはずだった列の集合と同期の後のキーだけを読み、外部キーと作る側が外れた理由を読まない。前提にする項目は既存の依存の規則が外す。決まった形の行で足りる",
                        Expectations + " の行 `plan-unique-replacement-*`"
                    )
                    .Within(ReplacementFormScope),
                NotGenerated
                    .Accepted(
                        "oracle-extended-string-size",
                        "文字列・RAW を 32,767 バイトまで伸ばせる Oracle の DB（MAX_STRING_SIZE = EXTENDED）の、4,000 バイトを超える列への変更",
                        "型カタログの上限は既定の STANDARD の値で、接続先の設定を取り込まないので、必ず入る変更も断られうる文に数える（余計な名指しだけで、同期は止めない）。テストの Oracle は STANDARD で、EXTENDED は作り直さないと試せない",
                        NotGenerated.Unguarded
                    )
                    .Within(TypeLimitSettingScope),
                NotGenerated.Accepted(
                    "mysql-long-varchar-with-key",
                    "MySQL の可変長の文字列の上限（varchar(16383)）の列",
                    "主キーの列と合わせると行の上限 65,535 バイトを超える（DB の事実）。上限の型は固定長の char(255) で確かめる",
                    NotGenerated.Unguarded
                ),
            ]
        )
        {
            Area = "sync-plan",
            Matrix = NotGeneratedMatrix.Outside(
                "同期計画の総当たりはスキーマ同期の計画と同期スクリプトを照らし、生成コードのランタイムの機能 × 実装先（双方向同期のランタイムを含む）のセルを流さない"
            ),
        };
}
