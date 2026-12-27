using System.IO;
using QuickER.Dialects;
using QuickER.Documents;
using QuickER.Model;
using QuickER.Services;
using QuickER.Tests.Provider;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Gui.Services.FormatRoundTrip;

/// <summary>1 組</summary>
/// <param name="Format">形式（<see cref="FormatNameFormGrid.DiagramFile"/> は図のファイル）</param>
/// <param name="Subject">名前の形を変える物</param>
/// <param name="Form">名前の形</param>
internal sealed record FormatNameFormCase(string Format, BlankNameSubject Subject, NameForm Form)
{
    public override string ToString() => $"{Format} × {Subject}-{Form}";
}

/// <summary>食い違い 1 件</summary>
/// <param name="Case">組</param>
/// <param name="Detail">食い違いの中身</param>
internal sealed record FormatNameFormProblem(FormatNameFormCase Case, string Detail);

/// <summary>名前の形が、形式の出力と図のファイルで失われないかの総当たり</summary>
/// <remarks>
/// 期待：出力が断る、違う面を告知するか運ばない面として宣言してある、読み戻して同じ図、のどれか。
/// 図のファイルの読込は、表と列の名前の <c>null</c> だけを断り、ほかの形はそのまま読む。
/// </remarks>
internal static class FormatNameFormGrid
{
    /// <summary>次元表と台帳の範囲</summary>
    public const string Scope = "format-name-forms";

    /// <summary>図のファイル（<see cref="JsonStorageService"/>）の水準</summary>
    public const string DiagramFile = "DiagramFile";

    /// <summary>作らない組と理由</summary>
    public static IReadOnlyList<(
        string Reason,
        Func<FormatNameFormCase, bool> Applies
    )> Impossible { get; } =
    [
        (
            "表と列の名前の null は図のファイルの読込が断るので、図に入らない",
            c =>
                c.Format != DiagramFile
                && c.Form == NameForm.Absent
                && !BlankNameGrid.IsConstraint(c.Subject)
        ),
        (
            "修飾した名前は図では 1 つの文字列なので、片側だけの null は無い（空の側は Empty が流す）",
            c =>
                c.Form == NameForm.Absent
                && c.Subject
                    is BlankNameSubject.TableAfterSchema
                        or BlankNameSubject.SchemaBeforeTable
        ),
        (
            "表と列に既定の名前は無い",
            c =>
                c.Form is NameForm.SameAsDefault or NameForm.DefaultInOtherCase
                && !BlankNameGrid.IsConstraint(c.Subject)
        ),
    ];

    /// <summary>次元表</summary>
    public static DimensionTable Table { get; } =
        new(
            EngineIds.FormatRoundTrip,
            [
                new Factor(
                    "Format",
                    [.. Formats().Select(name => new Level(name))],
                    "取込のある形式と図のファイル（取込の無い HTML は読み戻して比べられない）"
                ),
                Levels<BlankNameSubject>("Subject", "名前の形を変える物"),
                Levels<NameForm>("Form", "名前の形"),
            ],
            null,
            IsValid
        );

    /// <summary>台帳の行</summary>
    public static EngineDescriptor Descriptor { get; } =
        new(
            EngineIds.FormatRoundTrip,
            "NameForms",
            "名前の形の往復の総当たり（形式と図のファイル × 名前を持つ物 × 名前の形）",
            Table,
            0,
            [
                "tests/QuickER.Tests/Gui/Services/FormatRoundTrip/FormatNameFormGrid.cs",
                "tests/QuickER.Tests/Gui/Services/FormatRoundTrip/FormatNameFormKnownFailures.cs",
                "tests/QuickER.Tests/Gui/Services/FormatRoundTrip/FormatNameFormTests.cs",
                "tests/QuickER.Tests/Provider/BlankNameGrid.cs",
                "tests/QuickER.Tests/TestSupport/NameForms.cs",
            ],
            ["src/QuickER.Gui/Services", "src/QuickER.CodeReverse.CSharp", "src/QuickER.Document"]
        );

    /// <summary>全部の組</summary>
    public static IEnumerable<FormatNameFormCase> All() =>
        from format in Formats()
        from subject in Enum.GetValues<BlankNameSubject>()
        from form in Enum.GetValues<NameForm>()
        let formatCase = new FormatNameFormCase(format, subject, form)
        where !Impossible.Any(item => item.Applies(formatCase))
        select formatCase;

    /// <summary>組の因子</summary>
    public static Dictionary<string, string> Assign(FormatNameFormCase formatCase) =>
        new(StringComparer.Ordinal)
        {
            ["Format"] = formatCase.Format,
            ["Subject"] = formatCase.Subject.ToString(),
            ["Form"] = formatCase.Form.ToString(),
        };

    /// <summary>1 組を流し、食い違い（無ければ null）を返す</summary>
    public static string? Run(FormatNameFormCase formatCase)
    {
        var diagram = BlankNameGrid.Diagram(
            DialectNames.SqlServer,
            formatCase.Subject,
            formatCase.Form
        );

        return formatCase.Format == DiagramFile
            ? RunFile(formatCase, diagram)
            : RunFormat(FormatAxis.Axis.Get(formatCase.Format), diagram);
    }

    private static string? RunFormat(FormatAdapter adapter, ErDiagram diagram)
    {
        var settings = new FormatSettings();
        FormatArtifact artifact;

        try
        {
            artifact = adapter.Export(diagram, settings);
        }
        catch (InvalidOperationException)
        {
            return null;
        }

        using (artifact)
        {
            FormatImport imported;

            try
            {
                imported = adapter.Import(artifact, diagram.TargetDbms, settings);
            }
            catch (Exception ex)
            {
                return $"自分の出力を取込が断った（{ex.GetType().Name}）";
            }

            var notified = (adapter.DetectOmissions(diagram) ?? [])
                .SelectMany(kind => FacetKinds.OmissionFacets[kind])
                .ToHashSet();
            var facets = FormatRoundTripRunner
                .Compare(diagram, imported.Diagram)
                .Select(difference => difference.Facet)
                .Where(facet =>
                    facet == Facet.Structure
                    || (!notified.Contains(facet) && !adapter.NotCarriedFacets.Contains(facet))
                )
                .Distinct()
                .Order()
                .ToList();

            return facets.Count == 0
                ? null
                : $"告知なしに別の図になった（{string.Join("・", facets)}）";
        }
    }

    private static string? RunFile(FormatNameFormCase formatCase, ErDiagram diagram)
    {
        using var folder = new TestTempFolder();
        var path = Path.Combine(folder.Path, "names.json");
        JsonStorageService.SaveAtomic(path, new DiagramDocument { Schema = diagram });
        var loaded = JsonStorageService.TryLoad(path, out var document, out var error, out _);

        if (formatCase.Form == NameForm.Absent && !BlankNameGrid.IsConstraint(formatCase.Subject))
        {
            return error == DocumentLoadError.MissingRequiredText
                ? null
                : "名前の無い表か列を断らない";
        }

        if (!loaded)
        {
            return $"読めるはずの名前を断った（{error}）";
        }

        return FormatRoundTripRunner.Compare(diagram, document!.Schema).Count == 0
            ? null
            : "読み戻すと別の図になった";
    }

    private static IEnumerable<string> Formats() =>
        FormatAxis
            .Axis.Adapters.Where(adapter => adapter.CanImport)
            .Select(adapter => adapter.AxisValue)
            .Append(DiagramFile);

    /// <summary>割り当て（一部の因子でもよい）を含む組が 1 つでも成り立つか</summary>
    private static bool IsValid(IReadOnlyDictionary<string, string> assignment) =>
        All()
            .Any(formatCase =>
            {
                var levels = Assign(formatCase);

                return assignment.All(pair => levels[pair.Key] == pair.Value);
            });

    private static Factor Levels<T>(string name, string description)
        where T : struct, Enum =>
        new(
            name,
            [
                .. Enum.GetValues<T>()
                    .Select(value => new Level(value.ToString(), AxisMember.Of(value))),
            ],
            description
        );
}
