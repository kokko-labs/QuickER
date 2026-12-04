using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Xunit.Sdk;

namespace QuickER.Tests.TestSupport.Engines;

/// <summary>生成器が作らない形の 1 行</summary>
/// <param name="Id">宣言の中で一意の短い Id（小文字・数字・ハイフン）</param>
/// <param name="Shape">作らない形の短い説明</param>
/// <param name="Kind">
/// 種類（<see cref="KnownKind.Accepted"/>＝製品・DB・docs の事実で作らない／<see cref="KnownKind.Pending"/>＝水準を足す区切りがある）
/// </param>
/// <param name="FixedIn">Pending の直す区切り（Accepted は null）</param>
/// <param name="Reason">作らない理由（具体的に書く）</param>
/// <param name="Guard">
/// 受け持つ守り（CLAUDE.md の「ガード：」と同じ書き方。地図の名前・テストのクラスとメソッド・名前に続けた行 Id）。
/// どこでも見ていない形は <see cref="NotGenerated.Unguarded"/>
/// </param>
/// <remarks>
/// <para>
/// 行列のセルへ入力を渡す宣言（<see cref="NotGeneratedMatrix.Runtime"/>）の形は、守りを外すセル（<see cref="Cells"/>）か、
/// セルを外さない理由（<see cref="NoCellReason"/>）のちょうど一方を持つ。外したセルは機能 × 実装先の行列に「担当（作らない形 n）」と出る。
/// </para>
/// <para>
/// 方針（<see cref="Policy"/>）を持つ形は、方針の名前で束ねて行列の生成物の一覧に出る。
/// </para>
/// </remarks>
public sealed record NotGeneratedShape(
    string Id,
    string Shape,
    KnownKind Kind,
    string? FixedIn,
    string Reason,
    string Guard
)
{
    /// <summary>守りを外す機能 × 実装先の行列のセル（無ければ空）</summary>
    public IReadOnlyList<NotGeneratedCell> Cells { get; init; } = [];

    /// <summary>行列のセルを外さない理由（セルの担当の中で守りを外さない形だけ）</summary>
    public string? NoCellReason { get; init; }

    /// <summary>形を束ねる方針の Id（<see cref="NotGeneratedPolicies"/> のどれか。無ければ null）</summary>
    public string? Policy { get; init; }

    /// <summary>守りを外すセルを足した形（機能ごとに実装先の全部を足す）</summary>
    /// <param name="features">機能の名前</param>
    /// <param name="targets">実装先の名前</param>
    public NotGeneratedShape InCells(IReadOnlyList<string> features, params string[] targets) =>
        this with
        {
            Cells =
            [
                .. Cells,
                .. features.SelectMany(feature =>
                    targets.Select(target => new NotGeneratedCell(feature, target))
                ),
            ],
        };

    /// <summary>行列のセルを外さない形</summary>
    /// <param name="reason">セルを外さない理由</param>
    public NotGeneratedShape WithoutCell(string reason) => this with { NoCellReason = reason };

    /// <summary>
    /// 根拠の範囲（領域を持つ宣言の形だけ。Accepted は確かめた箱だけで領域の範囲の全体を覆う。範囲の無い Accepted は減るだけの写しに載っているときだけ通る）
    /// </summary>
    public EvidenceScope? Scope { get; init; }

    /// <summary>根拠の範囲を持つ形</summary>
    /// <param name="scope">根拠の範囲</param>
    public NotGeneratedShape Within(EvidenceScope scope) => this with { Scope = scope };

    /// <summary>方針で作らない形</summary>
    /// <param name="policy">方針</param>
    public NotGeneratedShape UnderPolicy(NotGeneratedPolicy policy) =>
        this with
        {
            Policy = policy.Id,
        };
}

/// <summary>生成器 1 つの作らない形の宣言</summary>
/// <param name="Generator">生成器の名前（型の名前）</param>
/// <param name="EngineParts">
/// 生成器の入力を受け取るエンジンの部分（<see cref="ProtectionNames.EnginePart"/> の形。どちらのアセンブリの台帳の部分でもよい）
/// </param>
/// <param name="Shapes">作らない形</param>
/// <param name="EmptyReason">作らない形が無い理由（<paramref name="Shapes"/> が空のときだけ書く）</param>
/// <remarks>
/// <para>
/// 機能 × 実装先の行列との関係（<see cref="Matrix"/>）は既定値を持たない。書き忘れた宣言は <see cref="NotGeneratedGuard.Problems"/> が名指しする。
/// </para>
/// </remarks>
public sealed record NotGeneratedDeclaration(
    string Generator,
    IReadOnlyList<string> EngineParts,
    IReadOnlyList<NotGeneratedShape> Shapes,
    string? EmptyReason = null
)
{
    /// <summary>機能 × 実装先の行列との関係（行列のセルへ入力を渡すか、行列の外か）</summary>
    public NotGeneratedMatrix? Matrix { get; init; }

    /// <summary>
    /// 分岐の軸の台帳の領域の Id（形の根拠の範囲を照らす範囲の全体の持ち主。<see cref="NoAreaReason"/> とちょうど一方）
    /// </summary>
    public string? Area { get; init; }

    /// <summary>
    /// 台帳の領域を持たない理由（GUI・名前・ツールの引数など、台帳の領域の軸で答える形でない生成器。形の根拠の範囲を求めない）
    /// </summary>
    public string? NoAreaReason { get; init; }
}

/// <summary>作らない形の宣言と、機能 × 実装先の行列の関係の種類</summary>
public enum NotGeneratedMatrixKind
{
    /// <summary>生成器の入力が行列の担当のセルへ渡る（形はどのセルを外すかを書く）</summary>
    Runtime,

    /// <summary>生成器は行列の外のエンジンへ入力を渡す（同期計画・名前・GUI など）</summary>
    Outside,
}

/// <summary>作らない形の宣言と、機能 × 実装先の行列の関係</summary>
/// <param name="Kind">種類</param>
/// <param name="Reason">行列の外である理由（<see cref="NotGeneratedMatrixKind.Outside"/> のときだけ）</param>
public sealed record NotGeneratedMatrix(NotGeneratedMatrixKind Kind, string? Reason)
{
    /// <summary>生成器の入力が行列の担当のセルへ渡る</summary>
    public static NotGeneratedMatrix Runtime { get; } = new(NotGeneratedMatrixKind.Runtime, null);

    /// <summary>生成器は行列の外のエンジンへ入力を渡す</summary>
    /// <param name="reason">行列の外である理由</param>
    public static NotGeneratedMatrix Outside(string reason) =>
        new(NotGeneratedMatrixKind.Outside, reason);
}

/// <summary>作らない形が守りを外す、機能 × 実装先の行列のセル 1 つ</summary>
/// <param name="Feature">機能の名前（行列の行の表の機能）</param>
/// <param name="Target">
/// 実装先の名前（<c>RuntimeTarget</c> の名前。宣言のファイルは Engines と BCL だけを参照するので文字列で書く）
/// </param>
public sealed record NotGeneratedCell(string Feature, string Target);

/// <summary>作らない形を束ねる方針（方針の名前で一覧に出す）</summary>
/// <param name="Id">方針の Id</param>
/// <param name="Name">方針の名前</param>
/// <param name="Slice">方針で作らない形の直す区切り（この区切りの Pending の形は方針を持ち、方針を持つ形はこの区切りの Pending）</param>
/// <param name="Basis">方針の根拠（CLAUDE.md の相対パスと見出し）</param>
public sealed record NotGeneratedPolicy(string Id, string Name, string Slice, string Basis);

/// <summary>作らない形の方針の正本</summary>
public static class NotGeneratedPolicies
{
    /// <summary>「QuickER 版を先にする」方針の直す区切り（台帳の入れない水準の区切りもこの値を使う）</summary>
    public const string QuickErFirstSlice = "きっかけ待ち（EF Core だけの空き）";

    /// <summary>
    /// 空き・不具合・改善は QuickER 版（ADO・インメモリ・リモート）を先にし、EF Core 版だけの空きはきっかけを待つ方針
    /// </summary>
    public static NotGeneratedPolicy QuickErFirst { get; } =
        new(
            "quicker-first",
            "QuickER 版を先にする",
            QuickErFirstSlice,
            "tests/QuickER.Tests/TestSupport/CLAUDE.md「作らない形の宣言」"
        );

    /// <summary>すべての方針</summary>
    public static IReadOnlyList<NotGeneratedPolicy> All { get; } = [QuickErFirst];
}

/// <summary>作らない形の行を作る</summary>
public static class NotGenerated
{
    /// <summary>受け持つ守りが無い（どのテストもその形を見ていない）ことの明示の印</summary>
    public const string Unguarded = "(no guard)";

    /// <summary>製品・DB・docs の事実で作らない形（直す区切りを持たない）</summary>
    /// <param name="id">Id</param>
    /// <param name="shape">形</param>
    /// <param name="reason">作らない理由（事実と根拠）</param>
    /// <param name="guard">受け持つ守り（無ければ <see cref="Unguarded"/>）</param>
    public static NotGeneratedShape Accepted(
        string id,
        string shape,
        string reason,
        string guard
    ) => new(id, shape, KnownKind.Accepted, null, reason, guard);

    /// <summary>水準を足す区切りがある形</summary>
    /// <param name="id">Id</param>
    /// <param name="shape">形</param>
    /// <param name="fixedIn">水準を足す区切り</param>
    /// <param name="reason">まだ作らない理由</param>
    /// <param name="guard">受け持つ守り（無ければ <see cref="Unguarded"/>）</param>
    public static NotGeneratedShape Pending(
        string id,
        string shape,
        string fixedIn,
        string reason,
        string guard
    ) => new(id, shape, KnownKind.Pending, fixedIn, reason, guard);
}

/// <summary>
/// 作らない形の宣言の検査：宣言の構造（理由・種類・区切り・Id・受け持つ守りの有無）と、種を使うエンジンの部分がどれも宣言を持つこと
/// </summary>
/// <remarks>
/// <para>
/// 宣言は生成器の隣の <c>{生成器}NotGenerated.cs</c> に置く純粋なデータ（この名前空間の型と BCL だけを参照する）。Integration の宣言は
/// QuickER.Tests にも Compile のリンクで入り、受け持つ守りの照合（地図の名前・テストの名前・行 Id）は QuickER.Tests が両方の宣言について行う。
/// </para>
/// <para>
/// 受け持つ守りの照合の関数は呼び出し側が渡す（<see cref="ReferenceProblems"/>）。照合は CLAUDE.md の照合と同じ関数で、
/// この名前空間を BCL と xUnit だけに保つため。
/// </para>
/// </remarks>
public static class NotGeneratedGuard
{
    /// <summary>宣言のファイルの名前の末尾</summary>
    public const string DeclarationFileSuffix = "NotGenerated.cs";

    /// <summary>種を使うエンジンの目印（テストのソースの本文にこの呼び出しがあれば種を使う）</summary>
    public const string SeedUseMarker = "SeedSource.Resolve(";

    /// <summary>Id の形</summary>
    private static readonly Regex IdPattern = new(
        "^[a-z0-9]+(?:-[a-z0-9]+)*$",
        RegexOptions.CultureInvariant
    );

    /// <summary>エンジンの部分の形（ID はエンジンの ID のどれか・部分は大文字で始まる英数字）</summary>
    private static readonly Regex EnginePartPattern = new(
        "^(?<id>[A-Za-z]+)/[A-Z][A-Za-z0-9]*$",
        RegexOptions.CultureInvariant
    );

    /// <summary>ファイルの名前が宣言のファイルか（CLAUDE.md の照合が、行 Id の照合の本文から外す）</summary>
    /// <param name="fileName">ファイルの名前（パスを含まない）</param>
    public static bool IsDeclarationFileName(string fileName) =>
        fileName.EndsWith(DeclarationFileSuffix, StringComparison.Ordinal);

    /// <summary>アセンブリの宣言を集める（静的なプロパティ・フィールドのうち型が <see cref="NotGeneratedDeclaration"/> のもの）</summary>
    /// <param name="assembly">アセンブリ</param>
    /// <returns>宣言を持つ型と宣言（型の完全な名前の序数順）</returns>
    public static IReadOnlyList<(Type Owner, NotGeneratedDeclaration Declaration)> InAssembly(
        Assembly assembly
    )
    {
        ArgumentNullException.ThrowIfNull(assembly);
        const BindingFlags flags =
            BindingFlags.Public
            | BindingFlags.NonPublic
            | BindingFlags.Static
            | BindingFlags.DeclaredOnly;
        var found = new List<(Type, NotGeneratedDeclaration)>();

        foreach (
            var type in assembly.GetTypes().OrderBy(type => type.FullName, StringComparer.Ordinal)
        )
        {
            var values = type.GetProperties(flags)
                .Where(property =>
                    property.PropertyType == typeof(NotGeneratedDeclaration)
                    && property.GetIndexParameters().Length == 0
                )
                .Select(property => property.GetValue(null))
                .Concat(
                    // 自動実装のプロパティの裏の field は数えない（プロパティと同じ宣言を 2 回数えてしまう）
                    type.GetFields(flags)
                        .Where(field =>
                            field.FieldType == typeof(NotGeneratedDeclaration)
                            && !field.IsDefined(typeof(CompilerGeneratedAttribute))
                        )
                        .Select(field => field.GetValue(null))
                );

            foreach (var value in values)
            {
                found.Add((type, (NotGeneratedDeclaration)value!));
            }
        }

        return found;
    }

    /// <summary>宣言の構造の問題をすべて並べる（無ければ空）</summary>
    /// <param name="declarations">宣言</param>
    public static IReadOnlyList<string> Problems(
        IReadOnlyList<NotGeneratedDeclaration> declarations
    )
    {
        ArgumentNullException.ThrowIfNull(declarations);
        var problems = new List<string>();
        var generators = new HashSet<string>(StringComparer.Ordinal);

        foreach (var declaration in declarations)
        {
            if (declaration is null)
            {
                problems.Add("null の宣言がある");
                continue;
            }

            var generator = string.IsNullOrWhiteSpace(declaration.Generator)
                ? "(生成器なし)"
                : declaration.Generator;

            if (string.IsNullOrWhiteSpace(declaration.Generator))
            {
                problems.Add($"{generator}: 生成器の名前が空");
            }
            else if (!generators.Add(declaration.Generator))
            {
                problems.Add($"{generator}: 同じ生成器の宣言が 2 つある");
            }

            CheckEngineParts(generator, declaration.EngineParts, problems);
            CheckShapes(generator, declaration, problems);
        }

        return problems;
    }

    /// <summary>
    /// 種を使うエンジンの部分（台帳の部分のうち、テストのソースの本文に <see cref="SeedUseMarker"/> があるもの）を並べる
    /// </summary>
    /// <param name="registry">エンジンの台帳</param>
    /// <param name="readSource">テストのソースの相対パス → 本文</param>
    public static IReadOnlyList<string> SeedUsingParts(
        IReadOnlyList<EngineDescriptor> registry,
        Func<string, string> readSource
    )
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(readSource);

        return
        [
            .. registry
                .Where(descriptor =>
                    descriptor.SourceFiles.Any(path =>
                        readSource(path).Contains(SeedUseMarker, StringComparison.Ordinal)
                    )
                )
                .Select(descriptor => ProtectionNames.EnginePart(descriptor.Id, descriptor.Part)),
        ];
    }

    /// <summary>
    /// 台帳のテストのソースの読み方（<see cref="SeedUsingParts"/> に渡す）：ファイルはその本文、フォルダはその下の C# のソースの本文をつないだもの
    /// （台帳はテストのソースにフォルダも書く）
    /// </summary>
    /// <param name="repositoryRoot">リポジトリの根</param>
    public static Func<string, string> SourceReader(string repositoryRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryRoot);

        return path =>
        {
            var full = Path.Combine(repositoryRoot, path);

            return Directory.Exists(full)
                ? string.Join(
                    '\n',
                    Directory
                        .EnumerateFiles(full, "*.cs", SearchOption.AllDirectories)
                        .Order(StringComparer.Ordinal)
                        .Select(File.ReadAllText)
                )
                : File.ReadAllText(full);
        };
    }

    /// <summary>種を使うエンジンの部分のうち、どの宣言の <see cref="NotGeneratedDeclaration.EngineParts"/> にも無いものを並べる</summary>
    /// <param name="declarations">宣言</param>
    /// <param name="seedUsingParts">種を使うエンジンの部分（<see cref="SeedUsingParts"/>）</param>
    public static IReadOnlyList<string> UndeclaredParts(
        IReadOnlyList<NotGeneratedDeclaration> declarations,
        IReadOnlyList<string> seedUsingParts
    )
    {
        ArgumentNullException.ThrowIfNull(declarations);
        ArgumentNullException.ThrowIfNull(seedUsingParts);
        var declared = declarations
            .Where(declaration => declaration?.EngineParts is not null)
            .SelectMany(declaration => declaration.EngineParts)
            .ToHashSet(StringComparer.Ordinal);

        return
        [
            .. seedUsingParts.Where(part => !declared.Contains(part)).Order(StringComparer.Ordinal),
        ];
    }

    /// <summary>受け持つ守りの照合の問題をすべて並べる（<see cref="NotGenerated.Unguarded"/> の行は照合しない）</summary>
    /// <param name="declarations">宣言</param>
    /// <param name="guardProblems">受け持つ守りの本文 → 照合の問題（CLAUDE.md の照合と同じ関数で作る）</param>
    public static IReadOnlyList<string> ReferenceProblems(
        IReadOnlyList<NotGeneratedDeclaration> declarations,
        Func<string, IReadOnlyList<string>> guardProblems
    )
    {
        ArgumentNullException.ThrowIfNull(declarations);
        ArgumentNullException.ThrowIfNull(guardProblems);

        return
        [
            .. declarations
                .Where(declaration => declaration?.Shapes is not null)
                .SelectMany(declaration =>
                    declaration
                        .Shapes.Where(shape =>
                            shape is not null
                            && !string.IsNullOrWhiteSpace(shape.Guard)
                            && shape.Guard != NotGenerated.Unguarded
                        )
                        .SelectMany(shape =>
                            guardProblems(shape.Guard)
                                .Select(problem => $"{declaration.Generator}/{shape.Id}: {problem}")
                        )
                ),
        ];
    }

    /// <summary>宣言の形の名前（<c>生成器/Id</c>）の集合（台帳の <c>NotGeneratedId</c> の実在の照合に使う）</summary>
    /// <param name="declarations">宣言</param>
    public static IReadOnlySet<string> ShapeNames(
        IReadOnlyList<NotGeneratedDeclaration> declarations
    )
    {
        ArgumentNullException.ThrowIfNull(declarations);

        return declarations
            .Where(declaration => declaration?.Shapes is not null)
            .SelectMany(declaration =>
                declaration
                    .Shapes.Where(shape => shape is not null)
                    .Select(shape => $"{declaration.Generator}/{shape.Id}")
            )
            .ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>問題があれば、すべて並べて赤にする</summary>
    /// <param name="title">見出し</param>
    /// <param name="problems">問題</param>
    public static void Verify(string title, IReadOnlyList<string> problems)
    {
        ArgumentNullException.ThrowIfNull(problems);

        if (problems.Count > 0)
        {
            throw new XunitException($"{title}:\n  " + string.Join("\n  ", problems));
        }
    }

    private static void CheckEngineParts(
        string generator,
        IReadOnlyList<string>? parts,
        List<string> problems
    )
    {
        if (parts is null || parts.Count == 0)
        {
            problems.Add($"{generator}: 入力を受け取るエンジンの部分が無い");
            return;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var part in parts)
        {
            var match = EnginePartPattern.Match(part ?? "");

            if (
                !match.Success
                || !EngineIds.All.Contains(match.Groups["id"].Value, StringComparer.Ordinal)
            )
            {
                problems.Add($"{generator}: エンジンの部分の形でない {part}");
            }
            else if (!seen.Add(part!))
            {
                problems.Add($"{generator}: エンジンの部分 {part} が重複している");
            }
        }
    }

    private static void CheckShapes(
        string generator,
        NotGeneratedDeclaration declaration,
        List<string> problems
    )
    {
        var shapes = declaration.Shapes ?? [];

        if (shapes.Count == 0)
        {
            if (string.IsNullOrWhiteSpace(declaration.EmptyReason))
            {
                problems.Add($"{generator}: 作らない形が無いのに、無い理由が無い");
            }
            else if (FactorInventoryGuard.IsVagueReason(declaration.EmptyReason.Trim()))
            {
                problems.Add(
                    $"{generator}: 作らない形が無い理由が具体的でない（{declaration.EmptyReason}）"
                );
            }
        }
        else if (declaration.EmptyReason is not null)
        {
            problems.Add($"{generator}: 作らない形があるのに、無い理由を持つ");
        }

        problems.AddRange(ShapeProblems(generator, shapes));
        CheckMatrix(generator, declaration.Matrix, shapes, problems);
        CheckPolicies(generator, shapes, problems);
        CheckArea(generator, declaration, shapes, problems);
    }

    /// <summary>
    /// 台帳の領域との関係の問題（領域と領域を持たない理由のちょうど一方・理由が具体的・領域を持たない宣言の形は根拠の範囲を持たない）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 領域の実在と形の根拠の範囲は、台帳の見える QuickER.Tests が <see cref="EvidenceScopes.ClaimProblems"/> で照らす。
    /// </para>
    /// </remarks>
    private static void CheckArea(
        string generator,
        NotGeneratedDeclaration declaration,
        IReadOnlyList<NotGeneratedShape?> shapes,
        List<string> problems
    )
    {
        var hasArea = !string.IsNullOrWhiteSpace(declaration.Area);
        var hasReason = !string.IsNullOrWhiteSpace(declaration.NoAreaReason);

        if (hasArea == hasReason)
        {
            problems.Add(
                $"{generator}: 台帳の領域（Area）と、領域を持たない理由（NoAreaReason）のちょうど一方を書く"
            );
        }

        if (hasReason && FactorInventoryGuard.IsVagueReason(declaration.NoAreaReason!.Trim()))
        {
            problems.Add(
                $"{generator}: 領域を持たない理由が具体的でない（{declaration.NoAreaReason}）"
            );
        }

        if (!hasArea)
        {
            foreach (var shape in shapes.Where(shape => shape?.Scope is not null))
            {
                problems.Add(
                    $"{generator}/{shape!.Id}: 領域を持たない宣言の形が根拠の範囲（Scope）を持つ（範囲は領域の範囲の全体で照らす）"
                );
            }
        }
    }

    /// <summary>
    /// 行列との関係の問題（関係の欠け・行列の外の理由・行列の外の宣言のセル・行列へ渡す宣言の形のセルとセルを外さない理由のちょうど一方）
    /// </summary>
    private static void CheckMatrix(
        string generator,
        NotGeneratedMatrix? matrix,
        IReadOnlyList<NotGeneratedShape?> shapes,
        List<string> problems
    )
    {
        if (matrix is null)
        {
            problems.Add(
                $"{generator}: 行列との関係（Matrix）が無い（NotGeneratedMatrix.Runtime か NotGeneratedMatrix.Outside(理由) を書く）"
            );
            return;
        }

        if (matrix.Kind == NotGeneratedMatrixKind.Outside)
        {
            if (string.IsNullOrWhiteSpace(matrix.Reason))
            {
                problems.Add($"{generator}: 行列の外である理由が無い");
            }
            else if (FactorInventoryGuard.IsVagueReason(matrix.Reason.Trim()))
            {
                problems.Add($"{generator}: 行列の外である理由が具体的でない（{matrix.Reason}）");
            }
        }
        else if (matrix.Reason is not null)
        {
            problems.Add($"{generator}: 行列へ渡す宣言なのに、行列の外である理由を持つ");
        }

        foreach (var shape in shapes)
        {
            if (shape is null)
            {
                continue;
            }

            var name = $"{generator}/{shape.Id}";
            var cells = shape.Cells ?? [];

            if (matrix.Kind == NotGeneratedMatrixKind.Outside)
            {
                if (cells.Count > 0 || shape.NoCellReason is not null)
                {
                    problems.Add(
                        $"{name}: 行列の外の宣言の形なのに、セルかセルを外さない理由を持つ"
                    );
                }

                continue;
            }

            if (cells.Count == 0 && shape.NoCellReason is null)
            {
                problems.Add(
                    $"{name}: 守りを外すセル（InCells）も、セルを外さない理由（WithoutCell）も無い"
                );
            }
            else if (cells.Count > 0 && shape.NoCellReason is not null)
            {
                problems.Add($"{name}: 守りを外すセルと、セルを外さない理由の両方を持つ");
            }
            else if (shape.NoCellReason is not null)
            {
                if (
                    string.IsNullOrWhiteSpace(shape.NoCellReason)
                    || FactorInventoryGuard.IsVagueReason(shape.NoCellReason.Trim())
                )
                {
                    problems.Add(
                        $"{name}: セルを外さない理由が具体的でない（{shape.NoCellReason}）"
                    );
                }
            }

            var seen = new HashSet<NotGeneratedCell>();

            foreach (var cell in cells)
            {
                if (
                    cell is null
                    || string.IsNullOrWhiteSpace(cell.Feature)
                    || string.IsNullOrWhiteSpace(cell.Target)
                )
                {
                    problems.Add($"{name}: 機能か実装先の名前が空のセルがある");
                }
                else if (!seen.Add(cell))
                {
                    problems.Add($"{name}: セル {cell.Feature} × {cell.Target} が重複している");
                }
            }
        }
    }

    /// <summary>
    /// 方針の問題（知らない方針・方針を持つ形が方針の区切りの Pending でない・方針の区切りの Pending の形が方針を持たない）
    /// </summary>
    private static void CheckPolicies(
        string generator,
        IReadOnlyList<NotGeneratedShape?> shapes,
        List<string> problems
    )
    {
        foreach (var shape in shapes)
        {
            if (shape is null)
            {
                continue;
            }

            var name = $"{generator}/{shape.Id}";
            var policy = NotGeneratedPolicies.All.FirstOrDefault(candidate =>
                candidate.Id == shape.Policy
            );

            if (shape.Policy is not null && policy is null)
            {
                problems.Add($"{name}: 知らない方針 {shape.Policy}");
            }
            else if (
                policy is not null
                && (shape.Kind != KnownKind.Pending || shape.FixedIn != policy.Slice)
            )
            {
                problems.Add(
                    $"{name}: 方針 {policy.Id} を持つのに、直す区切りが方針の区切り（{policy.Slice}）の Pending でない"
                );
            }

            var slicePolicy = NotGeneratedPolicies.All.FirstOrDefault(candidate =>
                shape.Kind == KnownKind.Pending && candidate.Slice == shape.FixedIn
            );

            if (slicePolicy is not null && shape.Policy != slicePolicy.Id)
            {
                problems.Add(
                    $"{name}: 直す区切りが方針の区切り（{slicePolicy.Slice}）なのに、方針 {slicePolicy.Id} を持たない（UnderPolicy）"
                );
            }
        }
    }

    /// <summary>
    /// 作らない形の行の並びの問題（Id の形と重複・形の説明・種類と直す区切り・理由・受け持つ守りの有無）。
    /// 同じ行の形を使うほかの宣言（値のプールの受けない水準）も、この検査を共有する
    /// </summary>
    /// <param name="owner">行の持ち主の名前（問題の文の先頭に付ける）</param>
    /// <param name="shapes">行（null の行も名指しする）</param>
    public static IReadOnlyList<string> ShapeProblems(
        string owner,
        IReadOnlyList<NotGeneratedShape?> shapes
    )
    {
        ArgumentNullException.ThrowIfNull(shapes);
        var problems = new List<string>();
        var ids = new HashSet<string>(StringComparer.Ordinal);

        foreach (var shape in shapes)
        {
            if (shape is null)
            {
                problems.Add($"{owner}: null の行がある");
                continue;
            }

            var name = $"{owner}/{shape.Id}";

            if (shape.Id is null || !IdPattern.IsMatch(shape.Id))
            {
                problems.Add($"{name}: Id の形でない（小文字・数字・ハイフン）");
            }
            else if (!ids.Add(shape.Id))
            {
                problems.Add($"{name}: Id が重複している");
            }

            if (string.IsNullOrWhiteSpace(shape.Shape))
            {
                problems.Add($"{name}: 形の説明が空");
            }

            if (
                KnownFailureSet.KindProblem(shape.Kind, shape.FixedIn, shape.Reason) is
                { } kindProblem
            )
            {
                problems.Add($"{name}: {kindProblem}");
            }

            if (string.IsNullOrWhiteSpace(shape.Reason))
            {
                if (shape.Kind != KnownKind.Accepted)
                {
                    problems.Add($"{name}: 理由が空");
                }
            }
            else if (FactorInventoryGuard.IsVagueReason(shape.Reason.Trim()))
            {
                problems.Add($"{name}: 理由が具体的でない（{shape.Reason}）");
            }

            if (string.IsNullOrWhiteSpace(shape.Guard))
            {
                problems.Add(
                    $"{name}: 受け持つ守りが空（どこでも見ていない形は NotGenerated.Unguarded を書く）"
                );
            }
        }

        return problems;
    }
}
