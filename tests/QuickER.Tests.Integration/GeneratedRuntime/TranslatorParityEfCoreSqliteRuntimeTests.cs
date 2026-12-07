using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using QuickER.Tests.GeneratedTranslatorParityEfCoreFixture;
using QuickER.Tests.TestSupport;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// <see cref="TranslatorParityEfCoreRuntimeTestsBase"/> の述語の表を、実ファイルの SQLite の EF Core 版 Repository へ流す派生
/// （Docker 不要＝CI で常時実行）
/// </summary>
/// <remarks>
/// フィクスチャは SQL Server 方言で生成したものをそのまま使う（生成の EF Core のコードはプロバイダに依らず、
/// <c>UseSqlite</c> で流せる）。スキーマは同じ図から SQLite の DDL で作る。
/// </remarks>
[Trait("Category", "Integration")]
[RuntimeCell(RuntimeFeatures.TranslatorParity, RuntimeTarget.EfCoreSqlite)]
public sealed class TranslatorParityEfCoreSqliteRuntimeTests
    : TranslatorParityEfCoreRuntimeTestsBase,
        IDisposable
{
    /// <summary>この派生の値の束縛の Theory が流す行（基底の <see cref="TranslatorParityEfCoreRuntimeTestsBase.Binding_MatchesCSharp"/> の出どころ）</summary>
    public static TheoryData<string> BindingIds() =>
        BindingIdsOf<TranslatorParityEfCoreSqliteRuntimeTests>();

    private readonly SqliteTempDatabase _db = CreateDatabase();

    /// <summary>この派生が使う一時 DB を作る（スキーマ準備の接続も軽いジャーナルで開く）</summary>
    /// <remarks>
    /// xunit は Theory の行ごとにクラスを作り直すので、各行は新しい DB に DDL を当ててシードを入れる。DDL とシードの自動コミットが
    /// 既定のジャーナルではそのたびに fsync するので、スキーマ準備と EF Core の接続はどちらも <see cref="SqliteLightJournal"/>
    /// の設定で開く（<c>tests/QuickER.Tests/TestSupport/CLAUDE.md</c>「SQLite のテストの DB」）。DB の作り方と下の構成は、
    /// <see cref="SqliteLightJournalTests"/> の行も呼んで、開いた接続が軽いジャーナルであることを確かめる。
    /// </remarks>
    internal static SqliteTempDatabase CreateDatabase() =>
        SqliteTempDatabase.Create(lightJournal: true);

    /// <summary>EF Core 版 Repository の DbContext の構成（SQLite・軽いジャーナル・パラメータの捕まえ方）</summary>
    internal static DbContextOptionsBuilder ConfigureContext(
        DbContextOptionsBuilder options,
        string connectionString
    ) =>
        options
            .UseSqlite(connectionString)
            .IgnoreServiceProviderCacheLimit()
            .AddInterceptors(
                SqliteLightJournal.EfCoreInterceptor,
                BindingParameterCapture.EfCoreInterceptor
            );

    /// <summary>EF Core（SQLite）の答えが C# と割れると分かっている行と、その理由</summary>
    /// <remarks>
    /// EF Core の SQLite プロバイダの文書（Microsoft Learn の「SQLite Database Provider - Limitations」の Query limitations）は、
    /// SQLite が持たない型（TimeSpan など）について、等値の比較は扱えるが、大小の比較と並び替えはクライアントの評価が要ると書く。
    /// TimeSpan の列の順序比較は、翻訳できない LINQ の式として <see cref="InvalidOperationException"/> で断られる（プロバイダの事実）。
    /// </remarks>
    private static readonly IReadOnlyDictionary<string, string> KnownRows = new Dictionary<
        string,
        string
    >(StringComparer.Ordinal)
    {
        ["time-scaled-less-finer"] = TimeSpanOrdering,
        ["time-out-of-day-less"] = TimeSpanOrdering,
        ["time-out-of-day-greater"] = TimeSpanOrdering,
        ["time-out-of-day-greater-or-equal-negative"] = TimeSpanOrdering,
        ["time-out-of-day-less-or-equal-negative"] = TimeSpanOrdering,
        ["time-out-of-day-value-on-left"] = TimeSpanOrdering,
        ["offset-less-instant-order-differs-from-local"] = OffsetOrdering,
        ["offset-greater-or-equal-instant"] = OffsetOrdering,
        ["offset-value-on-left"] = OffsetOrdering,
        ["column-datetime-to-offset-greater-or-equal"] = OffsetOrdering,
        ["offset-equals-same-instant-other-offset"] = OffsetText,
        ["offset-not-equals-same-instant-other-offset"] = OffsetText,
        ["offset-negated-equals"] = OffsetText,
        ["offset-in-mixed-offsets"] = OffsetText,
        ["int-key-sign-cast-equals-decimal-sign-boundary"] = SignOnlyCastDecimalValue,
        ["ordering-cast-only-key"] = UlongOrdering,
        ["comparer-contravariant-object-comparer-contains"] = TranslatorFixGap,
        ["comparer-sorted-object-set-contains"] = TranslatorFixGap,
        ["bigint-column-double-of-float-equals"] = TranslatorFixFloatColumnCast,
        ["wide-column-double-of-float-equals"] = TranslatorFixFloatColumnCast,
        ["wide-column-float-equals"] = TranslatorFixFloatColumnCast,
        ["boxed-decimal-bigint-equals-method-boxed-value"] = EqualsDecimalText,
        ["ulong-beyond-long-sign-cast-less"] = UInt64Ordering,
        ["ulong-value-sign-cast-greater-beyond-long"] = UInt64Ordering,
        ["ulong-value-sign-cast-less-or-equal-in-uint"] = UInt64Ordering,
        [OrdinalColumnEqualsRowId] = TranslatorFixUntranslatable,
        [OrdinalContainsValueRowId] = TranslatorFixUntranslatable,
        [CurrentCultureColumnEqualsRowId] = TranslatorFixUntranslatable,
        [InvariantCultureColumnEqualsRowId] = TranslatorFixUntranslatable,
    };

    /// <inheritdoc />
    /// <remarks>
    /// UInt64 のキーの並び替えの行：EF Core の SQLite プロバイダが ORDER BY の UInt64 の式を
    /// <see cref="NotSupportedException"/> で断る（理由は <see cref="UlongOrdering"/>）
    /// </remarks>
    protected override IReadOnlyDictionary<string, Type> KnownParameterRefusals { get; } =
        new Dictionary<string, Type>(StringComparer.Ordinal)
        {
            ["ordering-cast-only-key"] = typeof(NotSupportedException),
        };

    /// <inheritdoc />
    /// <remarks>
    /// 理由が <see cref="UlongOrdering"/>・<see cref="TimeSpanOrdering"/>・<see cref="OffsetOrdering"/>（プロバイダが断る）・<see cref="TranslatorFixUntranslatable"/>（EF Core
    /// が翻訳できずに断る）の行を、理由から機械的に
    /// 選ぶ。UInt64 のキーの並び替えの行は、並び替えのキーの値を変える変換を残す形でプロバイダが ulong の ORDER BY を断る。変換をはがして素の列で
    /// 並べると、例外にならずに C# と違う並びを返す
    /// </remarks>
    protected override IReadOnlySet<string> KnownRefusalsOnly { get; } =
        KnownRows
            .Where(pair =>
                pair.Value
                    is UlongOrdering
                        or TimeSpanOrdering
                        or OffsetOrdering
                        or TranslatorFixUntranslatable
            )
            .Select(pair => pair.Key)
            .ToHashSet(StringComparer.Ordinal);

    /// <summary>UInt64 のキーの並び替えの割り切りの理由</summary>
    private const string UlongOrdering =
        "EF Core の SQLite プロバイダは UInt64 の式で並べられず、NotSupportedException で断る（プロバイダの文書の Query limitations：SQLite が持たない型の比較と並び替えはクライアントの評価が要る。値の束縛の生成の表の既知の失敗の項目 "
        + TranslatorParityBindingKnownFailures.SqliteUlongOrderingFinding
        + "〔Accepted・範囲 EfCoreSqlite/binding〕と同じ型の制限）";

    /// <summary>整数の列を decimal へ広げた Equals を EF Core の SQLite プロバイダが文字列で比べる理由（4XT4 と同じ形の、箱に入れた受け手の Equals の腕）</summary>
    private const string EqualsDecimalText =
        "EF Core の SQLite プロバイダは整数の列を decimal へ広げた Equals を文字列の比較にし（Query() の条件の書き換えは == と Contains だけ）、整数の値の decimal がどの行とも等しくならない（値の束縛の生成の表の既知の失敗の指摘 "
        + TranslatorParityBindingKnownFailures.EfCoreSqliteEqualsDecimalTextFinding
        + " と同じ形。その規則は値の束縛の表の行を形で拾い、述語の表のこの行は Id で宣言する）";

    /// <summary>UInt64 の値の大小の比較を EF Core の SQLite プロバイダが断る理由（修正の区切り「翻訳器」の指摘 5XB4 の行）</summary>
    private const string UInt64Ordering =
        "EF Core の SQLite プロバイダは UInt64 の大小の比較を翻訳できず、InvalidOperationException で断る（プロバイダの文書の Query limitations。値の束縛の生成の表の既知の失敗の規則 efcore-sqlite-ulong-ordering と同じ形）。黙って違う行を返す形ではない（修正の区切り「翻訳器」の指摘 5XB4 の行で見た）";

    /// <summary>DateTimeOffset の列の大小の比較の割り切りの理由</summary>
    private const string OffsetOrdering =
        "EF Core の SQLite プロバイダは DateTimeOffset の列の大小の比較を翻訳できず、InvalidOperationException で断る（プロバイダの文書の Query limitations。docs/code-generation.ja.md「大文字小文字・空白・日付部品」の DateTimeOffset の既知の割り切り）";

    /// <summary>DateTimeOffset の列の等値の割り切りの理由</summary>
    private const string OffsetText =
        "SQLite は DateTimeOffset を TEXT で持ち、EF Core の SQLite プロバイダは等値と IN を TEXT の比較にするので、時差の違う同じ瞬間を等しいとしない（docs/code-generation.ja.md「大文字小文字・空白・日付部品」の DateTimeOffset の既知の割り切り）";

    /// <summary>TimeSpan の列の大小の比較の割り切りの理由</summary>
    private const string TimeSpanOrdering =
        "EF Core の SQLite プロバイダは TimeSpan の列の大小の比較を翻訳できず、InvalidOperationException で断る（プロバイダの文書の Query limitations：SQLite が持たない型の比較と並び替えはクライアントの評価が要る）";

    /// <inheritdoc />
    protected override IReadOnlyDictionary<string, string> Known => KnownRows;

    /// <inheritdoc />
    protected override async Task<ServiceProvider> CreateProviderAsync()
    {
        await _db.ResetSchemaAsync(Ct);
        await _db.ApplyDdlAsync(TranslatorParityEfCoreFixtureDefinition.Build(), Ct);

        return new ServiceCollection()
            .AddGeneratedEfCoreRepositories(options =>
                ConfigureContext(options, _db.ReadWriteCreateConnectionString)
            )
            .BuildServiceProvider();
    }

    /// <inheritdoc />
    protected override ServiceProvider CreateValueObjectProvider() =>
        ValueObjectBinding.CreateProvider(options =>
            ConfigureContext(options, _db.ReadWriteCreateConnectionString)
        );

    /// <summary>一時のデータベースを片付ける</summary>
    public void Dispose() => _db.Dispose();
}
