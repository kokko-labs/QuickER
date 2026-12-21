using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 値の束縛の生成の表（<c>TranslatorParityBindingRows</c>）が作らない形の宣言
/// （QuickER.Tests にもリンクで入るので、Integration の型を cref でも参照しない）
/// </summary>
/// <remarks>純粋なデータ（Engines の型と BCL だけを参照する）。</remarks>
internal static class TranslatorParityBindingRowsNotGenerated
{
    private static readonly string[] Feature = ["TranslatorParity"];

    /// <summary>EF Core 版の Pending を解く区切り（分岐の軸の台帳の <c>EfCorePendingReleaseSlice</c> と同じ文字列）</summary>
    private const string EfCorePendingReleaseSlice = "区切り「台帳の EF Core の Pending の解除」";

    /// <summary>
    /// NULL 許容の列の順序比較の否定を作らない形の根拠の範囲（述語の表の札 m6-negated-ordering の行が流れる箱を確かめ、EF Core 版の利用者のコードの形と
    /// EF Core の版の既定・プロバイダのオプションの構成を覆わない箱にする）
    /// </summary>
    private static readonly EvidenceScope NegatedOrderingScope = new(
        [
            ScopeBox.Of(
                ("target", ["AdoSqlServer", "AdoSqlite"]),
                ("writer", ["generated", "user-code"]),
                ("config", ["product-default", "driver-connection-option"])
            ),
            ScopeBox.Of(
                ("target", ["InMemory"]),
                ("writer", ["generated", "user-code"]),
                ("config", ["product-default"])
            ),
            ScopeBox.Of(
                (
                    "target",
                    [
                        "EfCoreSqlServer",
                        "EfCoreSqlite",
                        "EfCorePostgreSql",
                        "EfCoreMySql",
                        "EfCoreOracle",
                    ]
                ),
                ("writer", ["generated"]),
                ("config", ["product-default", "driver-connection-option"])
            ),
            ScopeBox.Of(
                ("target", ["Remote"]),
                ("writer", ["generated", "user-code"]),
                (
                    "config",
                    [
                        "product-default",
                        "ef-core-version-default",
                        "ef-core-provider-option",
                        "driver-connection-option",
                    ]
                )
            ),
        ],
        [
            new(
                ScopeBox.Of(
                    (
                        "target",
                        [
                            "EfCoreSqlServer",
                            "EfCoreSqlite",
                            "EfCorePostgreSql",
                            "EfCoreMySql",
                            "EfCoreOracle",
                        ]
                    ),
                    ("writer", ["user-code"]),
                    (
                        "config",
                        [
                            "product-default",
                            "ef-core-version-default",
                            "ef-core-provider-option",
                            "driver-connection-option",
                        ]
                    )
                ),
                LevelReason.Pending(
                    EfCorePendingReleaseSlice,
                    "EF Core 版の利用者のコードの形で NULL 許容の列の順序比較の否定を流す行が無いので、EF Core 版の同じ行の結果で確かめる"
                )
            ),
            new(
                ScopeBox.Of(
                    (
                        "target",
                        [
                            "EfCoreSqlServer",
                            "EfCoreSqlite",
                            "EfCorePostgreSql",
                            "EfCoreMySql",
                            "EfCoreOracle",
                        ]
                    ),
                    ("writer", ["generated"]),
                    ("config", ["ef-core-version-default", "ef-core-provider-option"])
                ),
                LevelReason.Pending(
                    EfCorePendingReleaseSlice,
                    "述語の表は EF Core の版の既定とプロバイダのオプションを変えた構成で流さないので、構成の既定の軸の水準として確かめる"
                )
            ),
        ]
    );

    /// <summary>
    /// 値の束縛の全体の成り立つ点の全部を確かめた範囲（作らない形がどの実装先にも当てはまるか、当てはまらない実装先ではその行を流すと、
    /// 形の理由に実装先ごとに書いた主張の範囲）
    /// </summary>
    private static readonly EvidenceScope WholeValueBindingScope = EvidenceScope.All(
        ScopeBox.Of(
            ("target", ["AdoSqlServer", "AdoSqlite"]),
            ("writer", ["generated", "user-code"]),
            ("config", ["product-default", "driver-connection-option"])
        ),
        ScopeBox.Of(
            ("target", ["InMemory"]),
            ("writer", ["generated", "user-code"]),
            ("config", ["product-default"])
        ),
        ScopeBox.Of(
            (
                "target",
                [
                    "EfCoreSqlServer",
                    "EfCoreSqlite",
                    "EfCorePostgreSql",
                    "EfCoreMySql",
                    "EfCoreOracle",
                    "Remote",
                ]
            ),
            ("writer", ["generated", "user-code"]),
            (
                "config",
                [
                    "product-default",
                    "ef-core-version-default",
                    "ef-core-provider-option",
                    "driver-connection-option",
                ]
            )
        )
    );

    /// <summary>
    /// QuickER 版・インメモリ・リモートのクライアントの ExecuteUpdate の経路を作らない形の根拠の範囲（値の束縛の全体の成り立つ点の全部を、確かめた箱で覆う）
    /// </summary>
    /// <remarks>
    /// <para>
    /// QuickER 版（ADO の SQL Server・SQLite）とインメモリ × 生成：生成の Repository は ExecuteUpdate を持たない。
    /// ADO の箱にドライバの接続のオプションも入れるのは、API が無いことは接続の設定に依らないからである。
    /// </para>
    /// <para>
    /// リモート × 生成：生成のリモートのクライアントの契約と実装（<c>IRemoteRepositoryCore</c>・<c>IRemoteRepository</c>・<c>HttpRemoteRepository*</c>）は
    /// ExecuteUpdate を持たず、ExecuteUpdate を出すテンプレートは <c>_08_EfCore.scriban</c> だけである。
    /// </para>
    /// <para>
    /// 書き手が利用者のコード：利用者が partial で足すメソッドは、生成の Repository の経路でも翻訳器の経路でもなく、この網が比べる対象の外である。
    /// </para>
    /// <para>
    /// EF Core 版の 5 方言：ExecuteUpdate の経路は QuickErDbContext にあり、EF Core 版の派生がこの経路を流す（主張は「EF Core 版にだけある」なので、
    /// そこでも成り立つことを確かめた）。
    /// </para>
    /// </remarks>
    private static readonly EvidenceScope QuickErExecuteUpdateScope = EvidenceScope.All(
        ScopeBox.Of(
            ("target", ["AdoSqlServer", "AdoSqlite"]),
            ("writer", ["generated", "user-code"]),
            ("config", ["product-default", "driver-connection-option"])
        ),
        ScopeBox.Of(
            ("target", ["InMemory"]),
            ("writer", ["generated", "user-code"]),
            ("config", ["product-default"])
        ),
        ScopeBox.Of(
            (
                "target",
                [
                    "EfCoreSqlServer",
                    "EfCoreSqlite",
                    "EfCorePostgreSql",
                    "EfCoreMySql",
                    "EfCoreOracle",
                    "Remote",
                ]
            ),
            ("writer", ["generated", "user-code"]),
            (
                "config",
                [
                    "product-default",
                    "ef-core-version-default",
                    "ef-core-provider-option",
                    "driver-connection-option",
                ]
            )
        )
    );

    /// <summary>EF Core の SQL Server の bigint の列の縮める変換と単一の値の等値を結果で表明しない形の Id</summary>
    public const string SqlServerNarrowingCastEqualityId =
        "efcore-sqlserver-narrowing-cast-equality-plan-dependent";

    /// <summary>
    /// 一部の実装先の派生だけが流さない組の宣言（<c>TranslatorParityBindingRows.TargetExclusions</c> の対。宣言の Id で除外とつなぎ、どの宣言も
    /// 除外の実装先のセルだけを外す）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 除外と宣言の対応は <c>NotGeneratedGuardTests</c>（Integration）が照合する（除外があって宣言が無い・宣言があって除外が無い、のどちらも赤）。
    /// </para>
    /// </remarks>
    public static IReadOnlyList<NotGeneratedShape> TargetExclusionShapes { get; } =
    [
        NotGenerated
            .Pending(
                SqlServerNarrowingCastEqualityId,
                "EF Core の SQL Server の bigint の列の縮める変換（(short)x.Id）と単一の値の等値（== と Equals のメソッド）",
                "きっかけ待ち",
                "答えが SQL Server の実行計画で決まるので、行は作り、EF Core の SQL Server の派生でだけ流さない（Pending efcore-narrowing-column-cast と同じく、EF Core の SQL Server プロバイダが CAST(id AS smallint) と書く形）。"
                    + "主キーの表の CAST(id AS smallint) = 値 は、最適化器が主キーの seek に書き換え（Clustered Index Seek の SEEK:([b].[id]=CONVERT(smallint,[@1],0))、WHERE に残る CONVERT(smallint,[b].[id],0) は seek で当てた行にだけ評価する）、smallint に入らない行を評価せずに 1 行を返す。"
                    + "同じ条件を FORCESCAN で流すと・主キーの無いヒープの表では、範囲の外の行で Arithmetic overflow の例外になる（SQL Server 2022 RTM-CU25 で確かめた）。"
                    + "順序の比べ方・IN は今の予測（断られる）のまま流す：順序は GetRangeThroughConvert で id の範囲の seek になり、範囲の中に範囲の外の値があるので断られる。範囲の外の値が無い表では断られないことがある",
                NotGenerated.Unguarded
            )
            .InCells(Feature, "EfCoreSqlServer"),
        NotGenerated
            .Accepted(
                MoneyValueObjectBeyondDecimalId,
                "EF Core の MySQL・Oracle の money の値オブジェクトの列と、decimal(19,4) に入らない値（整数部 16 桁の値・小数 5 桁の値）",
                "方言を MySQL・Oracle へ切り替えた生成物は money の列を decimal(19,4) にし、その列の値オブジェクトの Create がその型に入らない値を断る"
                    + "（整数部 16 桁の 1234567890123456.5 は「Enter at most 15 digits in the integer part」、小数 5 桁の行の値＋0.00004 は「Enter at most 4 digits after the decimal point」）。"
                    + "利用者はその値の値オブジェクトを作れないので、この値と比べる形は原理的に起こらない（2026-12-05 の Docker の実行で、MySQL・Oracle の派生のこの 8 行がこの文の例外で終わることを確かめた）。"
                    + "ほかの実装先は除外せずに行を流す（その実装先の Create がこの値を断れば、行が赤になる）",
                NotGenerated.Unguarded
            )
            .InCells(Feature, "EfCoreMySql", "EfCoreOracle")
            .Within(WholeValueBindingScope),
    ];

    /// <summary>EF Core の MySQL・Oracle の money の値オブジェクトの列と decimal(19,4) に入らない値の組を作らない形の Id</summary>
    public const string MoneyValueObjectBeyondDecimalId =
        "efcore-money-value-object-beyond-decimal-19-4";

    /// <summary>宣言</summary>
    public static NotGeneratedDeclaration Declaration { get; } =
        new(
            "TranslatorParityBindingRows",
            [ProtectionNames.EnginePart(EngineIds.GeneratedRuntime, "TranslatorParityBindings")],
            [
                .. TargetExclusionShapes,
                NotGenerated
                    .Accepted(
                        "quicker-execute-update",
                        "QuickER 版・インメモリ・リモートのクライアントの ExecuteUpdate の経路",
                        "QuickER 版・インメモリの Repository とリモートのクライアントは ExecuteUpdate を持たない（docs/code-generation-backends.md の EF Core モードの節：The generated repositories do not expose ExecuteUpdate）。ExecuteUpdate の経路は EF Core 版の QuickErDbContext にだけあり、EF Core 版の派生だけが流す",
                        NotGenerated.Unguarded
                    )
                    .WithoutCell(
                        "QuickER 版・インメモリの Repository とリモートのクライアントは ExecuteUpdate を持たないので、担当のセルにこの経路が無い"
                    )
                    .Within(QuickErExecuteUpdateScope),
                NotGenerated
                    .Accepted(
                        "json-collection-outside-efcore",
                        "QuickER 版とインメモリ（とリモート）の値の形 json-collection（EF.Parameter(list) で 1 本のパラメータにした値の並びの Contains）",
                        "EF.Parameter は EF Core の関数（Microsoft.EntityFrameworkCore.EF）で、生成の QuickER 版・インメモリのコードは EF Core を参照しないので、利用者がこの形を QuickER 版・インメモリのクエリに書くことは無い（書いても EF.Parameter をクライアントで呼ぶと EF Core が例外にする）。リモートのクライアントは式を送らない。EF Core 版の 5 方言の派生だけが流す（TranslatorParityBindingRows.RunsOn）",
                        NotGenerated.Unguarded
                    )
                    .WithoutCell(
                        "QuickER 版・インメモリの担当のセルが受ける式に EF Core の関数は現れないので、この形を外しても担当のセルの守りは減らない（原理的に起こらない形）"
                    )
                    .Within(WholeValueBindingScope),
                NotGenerated
                    .Accepted(
                        "lambda-aggregate-over-captured-collection",
                        "ラムダを含む値の式の単一の値を、捕捉したコレクションの集計（Max(p => p) など）で作る形",
                        "EF Core 版は捕捉したコレクションの集計を、パラメータのコレクションへの副問い合わせとしてサーバーで翻訳し、SQLite のプロバイダが NullReferenceException で断る。欠陥は EF Core 10.0.13 の SQLite プロバイダの SqliteSqlTranslatingExpressionVisitor.GenerateGreatest が呼ぶ ExpressionExtensions.InferTypeMapping にある（EF Core の issue は見つけていない。再現する述語は、捕捉した List<decimal> prices に対する x => x.BigParentId == prices.Max(p => p)）。値の束縛の分岐＝行に依らない値の判定に届かないので、単一の値は Select(p => p).First() で作る（同じく副問い合わせに翻訳される、ラムダの引数を持つ値の式）",
                        NotGenerated.Unguarded
                    )
                    .InCells(
                        Feature,
                        "AdoSqlServer",
                        "AdoSqlite",
                        "EfCoreSqlServer",
                        "EfCoreSqlite",
                        "EfCorePostgreSql",
                        "EfCoreMySql",
                        "EfCoreOracle",
                        "InMemory"
                    ),
                NotGenerated
                    .Accepted(
                        "date-part-other-than-date",
                        "日付部品のうち .Date 以外（Year・Month など整数を返す部品）と、オフセットつき日時の列の日付部品",
                        "値の束縛の分岐（列名の分からない式と比べる値の束縛）は .Date と同じ腕を通り、整数を返す部品の値は整数で束縛されて丸めの端を持たない。部品ごとの翻訳と時差の扱いは手書きの述語の Fact が持つ",
                        "`TranslatorParityRuntimeTestsBase.NullableValueAccess_MatchesCSharp`・`TranslatorParityRuntimeTestsBase.DateTimeOffsetParts_MatchCSharp`"
                    )
                    .InCells(
                        Feature,
                        "AdoSqlServer",
                        "AdoSqlite",
                        "EfCoreSqlServer",
                        "EfCoreSqlite",
                        "EfCorePostgreSql",
                        "EfCoreMySql",
                        "EfCoreOracle",
                        "InMemory"
                    ),
                NotGenerated
                    .Accepted(
                        "sign-only-cast-with-decimal-beyond-int",
                        "列の側の符号だけの変換（int の列の (uint)）× int の範囲の外の decimal の値（符号の境目 2147483648 など、折り返した負の値の行だけに当たる値）",
                        "符号だけの変換と組む値のプール（符号の境目・符号なしの型の最大）は、変換先の型の値（uint・ulong）で作る（SignCastValueOf）。decimal の値のプールは int の列の値の範囲（1 の周り）で作るので、int の範囲の外の decimal の値を符号だけの変換と組めない。水準を 1 つ足すと網羅の配列が組み直るので足さず、P1（SQLite の QuickER 版で、decimal へ広げた整数の列の元の型の範囲を uint にする腕）は述語の表の行が受け持つ",
                        "`table:TranslatorParityPredicates`（行 `int-key-sign-cast-equals-decimal-sign-boundary`）"
                    )
                    .InCells(
                        Feature,
                        "AdoSqlServer",
                        "AdoSqlite",
                        "EfCoreSqlServer",
                        "EfCoreSqlite",
                        "EfCorePostgreSql",
                        "EfCoreMySql",
                        "EfCoreOracle",
                        "InMemory"
                    ),
                NotGenerated
                    .Pending(
                        "column-types-outside-binding-table",
                        "TimeSpan（time）・DateTimeOffset（datetimeoffset）・binary / varbinary の列の型（述語の表の time-out-of-day・offset・binary の行が手書きで守る。varchar の列は生成の表の列の型 ansi〔varchar(20)〕と値のプール text-beyond-length で作る）",
                        "値の束縛の列の型の拡張（未起動）",
                        "列の型の水準を 3 つ足すと、3 因子の組（列の型 × 値の形 × 値のプールほか）で網羅の配列の行が倍近くになり、8 つの実装先で流す時間が増える。足すのは 8 実装先の時間を測ってから。それまでは手書きの述語の表の行が受け持つ",
                        "`table:TranslatorParityPredicates`（行 `time-out-of-day-equals`・`offset-equals-same-instant-other-offset`・`binary-equals-trailing-zero-value`）"
                    )
                    .InCells(
                        Feature,
                        "AdoSqlServer",
                        "AdoSqlite",
                        "EfCoreSqlServer",
                        "EfCoreSqlite",
                        "EfCorePostgreSql",
                        "EfCoreMySql",
                        "EfCoreOracle",
                        "InMemory"
                    ),
                NotGenerated
                    .Pending(
                        "datetime2-finer-than-column-scale",
                        "datetime2 の列の小数秒の桁より細かい値（datetime2(2) の列 at2 と 1/100 秒より細かい値）",
                        "値の束縛の列の型の拡張（未起動）",
                        "生成の表の datetime2 の列 at は datetime2（7 桁＝tick と同じ桁）で、DateTime にそれより細かい値は無い。図の datetime2(2) の列 at2 を列の型の水準に足せば作れるが、列の型を足すと網羅の配列の行が増えるので、列の型の拡張の区切りで時間を測ってから足す。それまでは手書きの述語の表の行が受け持つ",
                        "`table:TranslatorParityPredicates`（行 `datetime2-scaled-equals-finer`・`datetime2-scaled-less-finer`）"
                    )
                    .InCells(Feature, "AdoSqlServer", "EfCoreSqlServer"),
                NotGenerated
                    .Pending(
                        "utf8-collation-varchar-column",
                        "UTF-8 の照合順序（Latin1_General_100_CI_AS_SC_UTF8 など）の varchar の列 × 空白の判定（string.IsNullOrWhiteSpace。生成の表と述語の表の varchar の列は既定の照合順序で、UTF-8 の照合順序の列を持たない）",
                        "区切り「SQL Server の照合順序の列の水準」",
                        "QuickER 版の SQL Server の翻訳器は空白の判定を CAST(col AS nvarchar(max)) COLLATE Latin1_General_100_BIN2 NOT LIKE で書く。CAST が要るのは UTF-8 の照合順序の varchar の列のためで、CAST なしで Latin1 のバイナリの照合順序を当てると値がコードページ 1252 へ変換され、char.IsWhiteSpace が空白とする U+0085・U+1680・U+200A・U+2028・U+2029・U+202F・U+205F が ? になる（実 SQL Server で空白の 16 値中 7 文字が C# と割れた）。コードページ 932 の列（Japanese_CI_AS）は最適の写しが U+3000 を空白へ写すので CAST の有無で答えが変わらない。今の種の行はどれも UTF-8 の照合順序の列を持たないので、CAST を外す変異は等価で照らす行が無い。列の照合順序を列の型の水準に足す区切りで、UTF-8 の照合順序の varchar の列と空白の値のプールの組を足す",
                        NotGenerated.Unguarded
                    )
                    .InCells(Feature, "AdoSqlServer"),
                NotGenerated
                    .Pending(
                        "value-object-value-on-left",
                        "値オブジェクトの列の比べ方で値を左に書く形（RatioValue.Create(v) > x.Ratio など。生成の表はどの列の側の形も列を左に書く）",
                        "区切り「値の束縛と翻訳器の直し残し（4 回目の効果測定）」",
                        "値を左に書くと翻訳器は演算子を入れ替えて読むが、値オブジェクトの順序の演算子の null の扱い（null を最小とみなす）は向きで答えが変わる。生成の表に値の向きの因子が無く、足すと全部の列の側の形の行が倍になるので、直す区切りで値オブジェクトの列の行だけに足すかを決める",
                        NotGenerated.Unguarded
                    )
                    .InCells(
                        Feature,
                        "AdoSqlServer",
                        "AdoSqlite",
                        "InMemory",
                        "EfCoreSqlServer",
                        "EfCoreSqlite",
                        "EfCorePostgreSql",
                        "EfCoreMySql",
                        "EfCoreOracle"
                    ),
                NotGenerated
                    .Pending(
                        "integer-column-compared-with-double",
                        "整数の列と double の値（C# が列を double へ広げて比べる形＝SQLite の AsFloatingColumn の腕。型つきの Equals では ((double)x.Col).Equals(v)）",
                        "区切り「値の束縛と翻訳器の直し残し（4 回目の効果測定）」",
                        "整数の列の値のプールは列の型の整数と decimal の値だけで、double の値を持たない（double の値は値の側の縮める変換の元の値だけ）。浮動小数点の列の水準は列の側を double にする形で、整数の列を広げる形は簡易 DSL の総当たりの整数 × 浮動小数点の原子が受け持つ",
                        "`Dsl/SqliteMySql`"
                    )
                    .InCells(
                        Feature,
                        "AdoSqlServer",
                        "AdoSqlite",
                        "EfCoreSqlServer",
                        "EfCoreSqlite",
                        "EfCorePostgreSql",
                        "EfCoreMySql",
                        "EfCoreOracle",
                        "InMemory"
                    ),
                NotGenerated
                    .Accepted(
                        "boxed-datetime-other-type",
                        "日時の列の値の形 boxed で、2 つ目の要素を実行時の型の違う値にする形（日時の列は同じ型の DateTime を 2 つ並べる）",
                        "同じ瞬間を表す実行時の型の違う値（DateTimeOffset など）を、どの実装先も値として同じに比べる型が無い（SQLite は DateTimeOffset を時差つきの TEXT で束縛し、SQL Server は datetimeoffset へ変換して比べる）。要素の実行時の型を見ない翻訳器の分岐は数の列と bool の列の違う型の要素で通る",
                        NotGenerated.Unguarded
                    )
                    .InCells(
                        Feature,
                        "AdoSqlServer",
                        "AdoSqlite",
                        "EfCoreSqlServer",
                        "EfCoreSqlite",
                        "EfCorePostgreSql",
                        "EfCoreMySql",
                        "EfCoreOracle",
                        "InMemory"
                    ),
                NotGenerated
                    .Pending(
                        "sign-only-cast-over-narrow-integer-column",
                        "16 ビット以下の符号つきの整数の列 × 符号だけの変換（short → ushort・sbyte → byte）",
                        "値の束縛の列の型の拡張（未起動）",
                        "述語の表の図に smallint・sbyte の列が無い（図を変えないと作れない）。符号だけの変換の水準は int の列の (uint) と int・bigint の列の (ulong) で作り、CASE の折り返しの 2^n（SignWrapModulus）の 2^16・2^8 の腕は翻訳器の変換の表が SQL の文で受け持つ",
                        "`table:TranslatorConversions`（行 `column-sign-cast-short-to-ushort`・`column-sign-cast-sbyte-to-byte`）"
                    )
                    .InCells(
                        Feature,
                        "AdoSqlServer",
                        "AdoSqlite",
                        "EfCoreSqlServer",
                        "EfCoreSqlite",
                        "EfCorePostgreSql",
                        "EfCoreMySql",
                        "EfCoreOracle",
                        "InMemory"
                    ),
                NotGenerated
                    .Pending(
                        "ansi-value-object-column",
                        "Unicode でない文字列の列 ansi の値オブジェクトの列（AnsiValue）とその中の値（.Value）の形（生成の表は ansi を素の列の形だけで作る）",
                        "きっかけ待ち",
                        "AnsiValue は Equals(object) を基底へ委ねるだけの上書きを持つので、QuickER 版の翻訳器は == ・Equals・IN を利用者の Equals として束縛の前に断る（断る形は述語の表の行が固定する）。"
                            + "残る箱：EF Core 版とインメモリでの値オブジェクトの列の答えと、中の値（.Value）を Unicode でない列として束縛する形は確かめていない。"
                            + "値の束縛の生成の表に値オブジェクトの ansi の列を足すと、断られる行が束縛の比べ方の全部に並ぶので、Unicode でない値オブジェクトの列を EF Core 版で確かめるきっかけ（利用者の報告か EF Core 版の Pending の解除）で、中の値の形と一緒に足す",
                        "`table:TranslatorParityPredicates`（行 `vo-ansi-base-only-equals-operator`・`vo-ansi-base-only-equals-method`・`vo-ansi-base-only-equals-list-contains`）"
                    )
                    .InCells(
                        Feature,
                        "AdoSqlServer",
                        "AdoSqlite",
                        "EfCoreSqlServer",
                        "EfCoreSqlite",
                        "EfCorePostgreSql",
                        "EfCoreMySql",
                        "EfCoreOracle",
                        "InMemory"
                    ),
                NotGenerated
                    .Pending(
                        "boxed-string-other-type",
                        "文字列の列の値の形 boxed で、2 つ目の要素を実行時の型の違う値にする形（文字列の列は同じ型の string を 2 つ並べる）",
                        "きっかけ待ち",
                        "C# の object の要素の Equals は型の違う値（数など）と文字列を等しいとみなさないので、答えは「その要素は当たらない」。"
                            + "QuickER 版の翻訳器がその要素を束縛すると、SQLite は列の型の親和性で数を文字列へ変換して比べうる（'1' の行に 1 の要素が当たりうる）が、どの実装先でも確かめていない。"
                            + "要素の実行時の型を見る翻訳器の分岐は数の列と bool の列の違う型の要素で通る。文字列の列で割れが見つかったきっかけで、値の形 boxed の文字列の列に違う型の要素を足す",
                        NotGenerated.Unguarded
                    )
                    .InCells(
                        Feature,
                        "AdoSqlServer",
                        "AdoSqlite",
                        "EfCoreSqlServer",
                        "EfCoreSqlite",
                        "EfCorePostgreSql",
                        "EfCoreMySql",
                        "EfCoreOracle",
                        "InMemory"
                    ),
                NotGenerated
                    .Pending(
                        "nullable-column-negated-ordering",
                        "NULL 許容の素の列 × 順序比較の否定（ガードなしの !(x.Amount > v)。生成の表は比べ方に否定の水準を持たない）",
                        EfCorePendingReleaseSlice,
                        "作らない理由：NULL 許容の素の列の順序比較の否定は、述語の表の札 m6-negated-ordering の行（指摘 6XTA1・台帳の項目 m6-negated-ordering）が QuickER 版の SQL Server・SQLite、インメモリ、EF Core 版の 5 つの実装先ごとの答えを固定するので、生成の表には同じ形を作らない（QuickER 版の翻訳器は比較に直接乗った持ち上げた順序比較の否定を NegatedOrdering で (NOT (順序) OR SQL の側の辺 IS NULL) に書き、null の値は 1 = 1 にして C# と同じ行を返す。組み立てた条件の全体の否定は押し下げず、その行は既知の失敗の宣言 QuickErNegatedCompositeKnown が受ける）。残る箱：述語の表の行は EF Core 版を生成のコードと製品の既定・ドライバの接続のオプションの構成でだけ流すので、EF Core 版の利用者のコードの形と、EF Core の版の既定・プロバイダのオプションの構成は確かめていない",
                        "`table:TranslatorParityPredicates`（行 `nullable-decimal-negated-greater-value`・`nullable-decimal-negated-greater-null-variable`・`nullable-columns-negated-greater`・`nullable-int-negated-greater`）"
                    )
                    .InCells(
                        Feature,
                        "AdoSqlServer",
                        "AdoSqlite",
                        "EfCoreSqlServer",
                        "EfCoreSqlite",
                        "EfCorePostgreSql",
                        "EfCoreMySql",
                        "EfCoreOracle",
                        "InMemory"
                    )
                    .Within(NegatedOrderingScope),
            ]
        )
        {
            Area = "value-binding",
            Matrix = NotGeneratedMatrix.Runtime,
        };
}
