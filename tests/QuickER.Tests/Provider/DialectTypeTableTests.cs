using System.Globalization;
using AwesomeAssertions;
using QuickER.CodeGen.CSharp.Resources;
using QuickER.Dialects;
using QuickER.Provider;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Provider;

/// <summary>方言の型の表（<see cref="DialectTypeRows"/>）を流すテスト</summary>
public sealed class DialectTypeTableTests(ITestOutputHelper output)
{
    /// <summary>(行の Id, 方言) の組</summary>
    public static TheoryData<string, string> Cases => DialectTypeRows.Cases();

    /// <summary>方言（行列の軸の正本の並び）</summary>
    public static TheoryData<string> Dialects => new(DialectNames.All);

    [Theory(DisplayName = "[方言の型] 行の期待どおりに解析・書き出し・正規化・写像・変換される")]
    [MemberData(nameof(Cases))]
    public void Row_MatchesExpectation(string id, string dialect)
    {
        var row = DialectTypeRows.Table[id];
        var problems = DialectTypeRunner.Check(row.Input, dialect);

        problems
            .Should()
            .BeEmpty(
                $"行 {id}（{row.Description}）の {dialect} で 入力 {row.Input.DescribeInput()}：\n  "
                    + string.Join("\n  ", problems)
            );
    }

    [Fact(
        DisplayName = "[方言の型] 網羅しない組は一覧のとおり（種類 × 方言 × 観点・種類 × 方言 × 境界）"
    )]
    public void Coverage_MatchesDeclaredGaps()
    {
        var counter = new CoverageCounter(DialectTypeDimensions.Table);

        foreach (var row in DialectTypeRows.Table)
        {
            foreach (var dialect in row.Input.Expected.Keys)
            {
                DialectTypeDimensions.Observe(counter, row.Input, dialect);
            }
        }

        var report = counter.Report();
        report.WriteSummary(output);
        report.AssertGaps(DialectTypeDimensions.Gaps, DialectTypeDimensions.Scope, output: output);
    }

    /// <remarks>
    /// 診断の文は UI カルチャの言語で出て、書式の引数の並びが言語で違う（英語の型の食い違いは列が先）。開発機（日本語）だけで
    /// 流すと英語の CI でだけ赤になるので、どちらの言語でも流す。
    /// </remarks>
    [Theory(
        DisplayName = "[方言の型] マルチターゲットの方言のマッパーは、どの方言の図の型の名前も同じ C# 型へ写す（受け入れた食い違いは理由つきの一覧のとおり）"
    )]
    [InlineData("ja-JP")]
    [InlineData("en-US")]
    public void MultiTargetDialects_MapEveryTypeNameToSameCSharpType(string uiCulture)
    {
        var previous = CultureInfo.CurrentUICulture;
        DialectTypeMultiTarget.Result result;

        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo(uiCulture);
            result = DialectTypeMultiTarget.Run();
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }

        var problems = new List<string>();

        // 空振りの防止：その行の言語で流したこと。2 つの言語の型の食い違いの書式が違い（日本語のリソースが無いと日本語の行も
        // 英語の書式になる）、食い違いの文がどれもその行の言語の書式の書き出し（最初の {n} の前）で始まる
        var ownFormat = TypeMismatchFormat(uiCulture);
        var otherFormat = TypeMismatchFormat(uiCulture == "ja-JP" ? "en-US" : "ja-JP");
        var ownOpening = ownFormat[..ownFormat.IndexOf('{', StringComparison.Ordinal)];

        if (ownFormat == otherFormat)
        {
            problems.Add(
                $"ja-JP と en-US の型の食い違いの書式が同じ（言語のリソースが無く、{uiCulture} の行を流せていない）"
            );
        }

        problems.AddRange(
            result
                .Mismatches.Where(item =>
                    !item.Message.StartsWith(ownOpening, StringComparison.Ordinal)
                )
                .Select(item =>
                    $"{item.DiagramDialect} の図の「{item.Name}」の文が {uiCulture} の書式の書き出し「{ownOpening}」で始まらない：{item.Message}"
                )
        );

        // 空振りの防止：マルチターゲットの方言が 2 つ以上あり、どの方言の図にも名前がある
        if (result.NamesByDialect.Count < 2)
        {
            problems.Add(
                $"マルチターゲットの方言が {result.NamesByDialect.Count} 個（2 つ以上のはず）"
            );
        }

        problems.AddRange(
            result
                .NamesByDialect.Where(pair => pair.Value.Count == 0)
                .Select(pair => $"{pair.Key} の図の型の名前が 0 個（名前の出どころが空）")
        );
        problems.AddRange(
            result.OtherErrors.Select(error => "型の食い違いでない生成のエラー：" + error)
        );

        var accepted = DialectTypeMultiTarget
            .Accepted.Select(item => (item.Name, item.DiagramDialect))
            .ToHashSet();
        problems.AddRange(
            result
                .Mismatches.Where(item => !accepted.Contains((item.Name, item.DiagramDialect)))
                .Select(item => $"{item.DiagramDialect} の図の「{item.Name}」：{item.Message}")
        );

        var observed = result
            .Mismatches.Select(item => (item.Name, item.DiagramDialect))
            .ToHashSet();
        problems.AddRange(
            DialectTypeMultiTarget
                .Accepted.Where(item => !observed.Contains((item.Name, item.DiagramDialect)))
                .Select(item =>
                    $"受け入れた食い違い（{item.DiagramDialect} の図の「{item.Name}」）が起きない（一覧から外す）"
                )
        );

        foreach (var (dialect, names) in result.NamesByDialect)
        {
            output.WriteLine($"{dialect} の図：型の名前 {names.Count} 個");
        }

        problems.Should().BeEmpty(string.Join("\n", problems));
    }

    /// <summary>図に書いた綴りと、その綴りで作った列を取り込むと返る表記を、型マッパーと型カタログが同じ型として読むことを検証する</summary>
    /// <remarks>
    /// 別名・修飾語・配列の規則を、正規化・型マッパー・型カタログの 1 か所だけに足すとこのテストが赤になる
    /// （図から生成したコードと、取り込み直した図から生成したコードの型が割れる）。
    /// </remarks>
    [Theory(
        DisplayName = "[方言の型] 図に書いた綴りと取り込んだ表記は、どの綴りでも同じ C# の型・同じ正規型になる"
    )]
    [MemberData(nameof(Dialects))]
    public void EverySpelling_ReadsSameTypeAsImportedNotation(string dialect)
    {
        var spellings = DialectTypeSpellingSweep.SpellingsOf(dialect);
        output.WriteLine($"{dialect}：綴り {spellings.Count} 個");

        // 空振りの防止：どの方言も、選択肢の名前 × 引数の全部で 100 個を超える
        spellings.Should().HaveCountGreaterThan(100);

        var problems = DialectTypeSpellingSweep.Mismatches(dialect, spellings);
        problems
            .Should()
            .BeEmpty(
                $"{dialect} の食い違い {problems.Count} 件：\n  "
                    + string.Join("\n  ", problems.Take(40))
            );
    }

    /// <summary>図に書ける綴り・取り込むと返る表記は、その方言の DDL と同期へ書ける</summary>
    /// <remarks>
    /// 綴りは型カタログの選択肢と別名の表の全部の名前から組むので、選択肢か別名を足すと自動で対象に入る。
    /// 取込の表記の行（<c>ImportSpelling</c>）の期待の表記も流す。
    /// </remarks>
    [Theory(
        DisplayName = "[方言の型] 型の選択肢・別名の綴りと、取り込んだ表記は、どれもその方言の DDL へ書ける"
    )]
    [MemberData(nameof(Dialects))]
    public void WritableSpellings_AreSafe(string dialect)
    {
        var spellings = DialectTypeSpellingSweep.WritableSpellingsOf(dialect);
        output.WriteLine($"{dialect}：綴り {spellings.Count} 個");

        // 空振りの防止：どの方言も、選択肢の名前 × 引数の全部で 100 個を超える
        spellings.Should().HaveCountGreaterThan(100);

        spellings
            .Where(spelling => !DialectTypeRunner.IsSafe(spelling, dialect))
            .Should()
            .BeEmpty();
    }

    /// <summary>その UI カルチャで解決する型の食い違いの診断の書式（resx）</summary>
    private static string TypeMismatchFormat(string uiCulture) =>
        Strings.ResourceManager.GetString(
            nameof(Strings.CodeGen_Error_TypeMismatch),
            new CultureInfo(uiCulture)
        ) ?? string.Empty;

    [Theory(
        DisplayName = "[方言の型] プロバイダは方言の名前・表示名・既定のポート・型の選択肢・部品を結線している"
    )]
    [MemberData(nameof(Dialects))]
    public void Provider_IsWired(string dialect)
    {
        var adapter = DialectTypeAxis.Get(dialect);
        var provider = adapter.Provider;

        provider.Name.Should().Be(dialect);
        provider.DisplayName.Should().Be(adapter.ExpectedDisplayName);
        provider.DefaultPort.Should().Be(adapter.ExpectedDefaultPort);
        provider.TypeCatalog.DataTypes.Should().BeSameAs(adapter.ExpectedDataTypes);
        provider.TypeCatalog.DataTypes.Should().NotBeEmpty();
        adapter
            .Components.Select(component => component.GetType())
            .Should()
            .Equal(adapter.ExpectedComponentTypes);

        var registry = new DatabaseProviderRegistry(
            DialectTypeAxis.Axis.Adapters.Select(other => other.Provider)
        );
        registry.Get(dialect).Should().BeSameAs(provider);
        registry.All.Should().HaveCount(DialectNames.All.Count);
    }

    /// <summary>引数が無いと使えず、候補に引数つきの例を出す種類（方言ごと。書かない方言は無い）</summary>
    private static readonly Dictionary<string, string[]> CandidatesWithArgument = new(
        StringComparer.Ordinal
    )
    {
        [DialectNames.SqlServer] =
        [
            "ansifixedstring(10)",
            "decimal(18,2)",
            "fixedbinary(10)",
            "fixedstring(10)",
        ],
        [DialectNames.MySql] =
        [
            "ansifixedstring(10)",
            "decimal(18,2)",
            "fixedbinary(10)",
            "fixedstring(10)",
        ],
        [DialectNames.Oracle] = ["ansifixedstring(10)", "fixedbinary(10)", "fixedstring(10)"],
        [DialectNames.PostgreSql] = [],
        [DialectNames.Sqlite] = [],
    };

    /// <summary>クエリの型トークンの候補は、使えない型を含まず、方言の宣言で使える種類を 1 つずつ全部含むことを検証する</summary>
    /// <remarks>
    /// 使える種類は方言の表の宣言のセルから取る（製品の判定から作ると、判定が狭まったときに候補と期待が一緒に減って見逃す）。
    /// </remarks>
    [Theory(
        DisplayName = "[方言の型] クエリの型の候補は、どれも使えて、使える種類を 1 つずつ全部含む"
    )]
    [MemberData(nameof(Dialects))]
    public void QueryTypeCandidates_AreExactlyUsableKinds(string dialect)
    {
        var provider = DialectTypeAxis.Get(dialect).Provider;
        var candidates = QueryTypeTokenResolver.GetCandidates(provider);

        candidates
            .Where(candidate => QueryTypeTokenResolver.Resolve(provider, candidate).Type is null)
            .Should()
            .BeEmpty("使えない型を候補に出さない");
        candidates
            .Select(candidate =>
                CanonicalTypeToken.TryParse(candidate, out var canonical)
                    ? canonical.Kind.ToString()
                    : $"読めない候補 {candidate}"
            )
            .Should()
            .BeEquivalentTo(
                DialectTypeRows
                    .DeclaredNatives(dialect)
                    .Select(declared => declared.Kind.ToString()),
                "使える種類が候補から抜けず、同じ種類が 2 つ出ない"
            );
        candidates
            .Where(candidate => candidate.Contains('('))
            .Should()
            .BeEquivalentTo(
                CandidatesWithArgument[dialect],
                "引数は、無いと使えない種類にだけ付ける"
            );
    }

    /// <summary>
    /// 表が読む長さを要する種類の値の写し（<see cref="DialectTypeAxis.LengthKinds"/>）は、製品の分類
    /// （<see cref="CanonicalTypeToken.HasLengthArgument"/>）と一致する
    /// </summary>
    /// <remarks>
    /// <para>
    /// 表の行の集合と次元表は静的な初期化で組むので、製品の分類を呼ばずに写しを読む。写しと製品の分類の照合は、実行時に流すこの行だけが
    /// 受け持ち、製品の分類の変異（種類を足す・外す・判定を反転する）はこの行が赤になって殺す。
    /// </para>
    /// </remarks>
    [Fact(DisplayName = "[方言の型] 表が読む長さを要する種類の写しは製品の分類と一致する")]
    public void LengthKinds_MatchCanonicalTypeToken() =>
        DialectTypeAxis
            .LengthKinds.Should()
            .BeEquivalentTo(
                Enum.GetValues<CanonicalTypeKind>().Where(CanonicalTypeToken.HasLengthArgument)
            );

    /// <summary>型の表記の安全性の行（<c>safe-clause-*</c>）が持つ句の語の写しは、製品の一覧と一致する</summary>
    [Fact(DisplayName = "[方言の型] 句の語の写しは型の表記の安全性の判定の一覧と一致する")]
    public void ClauseKeywords_MatchSqlTypeText()
    {
        SqlTypeText
            .ColumnClauseKeywords.Should()
            .BeEquivalentTo([
                .. DialectTypeRows.ClauseOnlyKeywords,
                .. DialectTypeRows.ClauseKeywordsUsableAsTypeName,
            ]);
        SqlTypeText
            .ColumnClauseKeywordsUsableAsTypeName.Should()
            .BeEquivalentTo(DialectTypeRows.ClauseKeywordsUsableAsTypeName);
    }

    /// <summary>型の表記の安全性の行が持つ、名前と後ろの語の並びの写しは、製品の一覧と一致する</summary>
    [Fact(DisplayName = "[方言の型] 複数語の名前と後ろの語の並びの写しは、製品の一覧と一致する")]
    public void TypeWords_MatchSqlTypeText()
    {
        SqlTypeText.MultiWordNames.Should().BeEquivalentTo(DialectTypeRows.MultiWordTypeNames);
        SqlTypeText.Qualifiers.Should().BeEquivalentTo(DialectTypeRows.TypeQualifiers);
        SqlTypeText.IntervalRanges.Should().BeEquivalentTo(DialectTypeRows.IntervalRanges);
        SqlTypeText
            .CharacterSetIntroducers.Should()
            .BeEquivalentTo(DialectTypeRows.CharacterSetIntroducers);
    }

    /// <summary>型の名前に使える語の方言の宣言は、表の写しと一致し、知らない方言名を断る</summary>
    [Fact(DisplayName = "[方言の型] 型の名前に使える語の方言の宣言は、表の写しと一致する")]
    public void TypeNameWords_MatchTable()
    {
        foreach (var dialect in DialectNames.All)
        {
            TypeNameWords
                .AcceptsAnyWords(dialect)
                .Should()
                .Be(dialect == DialectNames.Sqlite, dialect);
            TypeNameWords
                .AcceptsSchemaQualifiedName(dialect)
                .Should()
                .Be(dialect == DialectNames.PostgreSql, dialect);
            TypeNameWords
                .NonTypeFirstWords(dialect)
                .Should()
                .BeEquivalentTo(
                    dialect == DialectNames.Oracle ? DialectTypeRows.OracleNonTypeFirstWords : [],
                    dialect
                );
        }

        // 型が空でも、知らない方言名は断る
        var unknown = () => SqlTypeText.IsSafe(null, "db2");
        unknown.Should().Throw<ArgumentException>().WithParameterName("dialect");
    }

    /// <summary>
    /// アダプタの「書き出しに上限がある種類」の宣言が型カタログと一致する（宣言は網羅の規則が上限の境界の組を外すのに使う）
    /// </summary>
    /// <remarks>
    /// 長さ・精度・小数秒を持つ種類で、小さい値を書き出せる種類について、上限は「とても大きな値を書き出さない」ことと同じ。
    /// 小さい値も書き出せない種類（Oracle の Time）は上限の宣言の対象に入らない。
    /// </remarks>
    [Theory(DisplayName = "[方言の型] 書き出しに上限がある種類の宣言は型カタログと一致する")]
    [MemberData(nameof(Dialects))]
    public void WriteLimitedKinds_MatchCatalog(string dialect)
    {
        var adapter = DialectTypeAxis.Get(dialect);
        var actual = new HashSet<CanonicalTypeKind>();

        foreach (var kind in Enum.GetValues<CanonicalTypeKind>())
        {
            var (small, huge) = Probes(kind);

            if (small is null || huge is null || !adapter.Catalog.TryFormat(small, out _))
            {
                continue;
            }

            if (!adapter.Catalog.TryFormat(huge, out _))
            {
                actual.Add(kind);
            }
        }

        actual.Should().BeEquivalentTo(adapter.WriteLimitedKinds);
    }

    /// <summary>
    /// アダプタの「解析が返し得る種類」の宣言が、型の選択肢・全種類の代表値の書き出し・表の行の表記の入力を解析した種類と一致する
    /// （宣言は網羅の規則が表記を入力にする観点の組を外すのに使う。宣言を狭めると欠けが黙って消えるので、根拠の集合と照合する）
    /// </summary>
    [Theory(DisplayName = "[方言の型] 解析が返し得る種類の宣言は型カタログの解析と一致する")]
    [MemberData(nameof(Dialects))]
    public void ParsedKinds_MatchCatalog(string dialect)
    {
        var adapter = DialectTypeAxis.Get(dialect);
        var texts = new List<string>(adapter.Catalog.DataTypes);

        foreach (var kind in Enum.GetValues<CanonicalTypeKind>())
        {
            if (
                adapter.Catalog.TryFormat(
                    DialectTypeRows.RepresentativeSample(kind),
                    out var native
                )
            )
            {
                texts.Add(native);
            }
        }

        foreach (var row in DialectTypeRows.Table)
        {
            if (row.Input.Expected.ContainsKey(dialect) && row.Input.Input is string text)
            {
                texts.Add(text);
            }
        }

        var actual = texts
            .Select(text =>
                adapter.Catalog.TryParse(text, out var canonical)
                    ? canonical.Kind
                    : (CanonicalTypeKind?)null
            )
            .OfType<CanonicalTypeKind>()
            .ToHashSet();

        actual
            .Order()
            .Should()
            .Equal(
                adapter.ParsedKinds.Order(),
                $"{dialect} の解析が返した種類：{string.Join(", ", actual.Order())}"
            );
    }

    private static (CanonicalType? Small, CanonicalType? Huge) Probes(CanonicalTypeKind kind)
    {
        if (CanonicalTypeToken.HasLengthArgument(kind))
        {
            return (
                new CanonicalType(kind, Length: 10),
                new CanonicalType(kind, Length: 100_000_000)
            );
        }

        return kind switch
        {
            CanonicalTypeKind.Decimal => (
                new CanonicalType(kind, Precision: 10, Scale: 0),
                new CanonicalType(kind, Precision: 100_000, Scale: 0)
            ),
            CanonicalTypeKind.Time
            or CanonicalTypeKind.DateTime
            or CanonicalTypeKind.DateTimeOffset => (
                new CanonicalType(kind, Precision: 3),
                new CanonicalType(kind, Precision: 100)
            ),
            _ => (null, null),
        };
    }
}
