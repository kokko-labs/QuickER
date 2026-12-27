using QuickER.Cli.Resources;
using QuickER.Model;
using QuickER.Provider;

namespace QuickER.Cli;

/// <summary>DDL を書く図と、図の方言から切り替えたときの警告の行</summary>
/// <param name="Diagram">DDL を書く図（切り替えたときは写し、同じ方言なら読み込んだ図そのもの）</param>
/// <param name="WarningLines">警告の行（切り替えないときは空）</param>
internal sealed record DdlDialectSwitchOutput(ErDiagram Diagram, IReadOnlyList<string> WarningLines)
{
    /// <summary>
    /// 図と違う方言で DDL を書くときの図と警告の行を作る。図の対象 DBMS が未対応なら null と誤りの文を返す
    /// </summary>
    /// <remarks>
    /// <para>
    /// CLI の <c>quicker ddl</c> と MCP の <c>generate_ddl</c> が通す 1 か所。図の写しは
    /// <see cref="DiagramDialectSwitch.Switch"/>（GUI の対象 DBMS の切替と同じ変換）が作り、警告の行はその結果だけから組む
    /// （2 つの入口で変換と名指しが割れない）。文は CLI の resx で、MCP は UI 言語を英語に固定して呼ぶので英語になる。
    /// </para>
    /// <para>
    /// 図の方言は <see cref="GenerationExecutor.ResolveProviderName"/> に明示を渡さずに決める（対象 DBMS が空なら sqlserver）。
    /// その名前が未対応なら、変換の元が分からないので書かずに断る（推測しない）。図の方言を省いた入口はこの前に
    /// 未対応の方言として断っているので、ここへ来るのは図と違う方言を明示したときだけ。
    /// </para>
    /// <para>
    /// 警告は、切り替えたら必ず 1 行（切り替えたこと・図のファイルは変えないこと）を出し、続けて種類ごとに
    /// 列を名指しする行（変換できない列・桁を付けて変換した列・NULL 許容にした行バージョンの列・外した採番の印・自動採番の無くなる列）を、
    /// 名指す列があるときだけ出す。並びは GUI の確認ダイアログの節と同じ。
    /// </para>
    /// </remarks>
    /// <param name="diagram">読み込んだ図</param>
    /// <param name="to">DDL を書く方言のプロバイダ</param>
    public static (DdlDialectSwitchOutput? Output, string? Error) Prepare(
        ErDiagram diagram,
        IDatabaseProvider to
    )
    {
        var fromName = GenerationExecutor.ResolveProviderName(null, diagram);

        if (!GenerationExecutor.IsRegisteredProvider(fromName))
        {
            return (
                null,
                string.Format(
                    Strings.Cli_DdlDiagramTargetDbmsUnsupported,
                    SqlComment.Sanitize(fromName),
                    GenerationExecutor.RegisteredProviderNames,
                    to.Name
                )
            );
        }

        var from = GenerationExecutor.ResolveProvider(fromName);
        var result = DiagramDialectSwitch.Switch(diagram, from, to);

        return (new DdlDialectSwitchOutput(result.Diagram, WarningLinesOf(result, from, to)), null);
    }

    /// <summary>切り替えの結果を警告の行にする（切り替えないときは空）</summary>
    private static IReadOnlyList<string> WarningLinesOf(
        DiagramDialectSwitchResult result,
        IDatabaseProvider from,
        IDatabaseProvider to
    )
    {
        if (!result.IsSwitched)
        {
            return [];
        }

        var lines = new List<string>
        {
            string.Format(Strings.Cli_DdlDialectSwitched, to.Name, from.Name),
        };

        AddNamedLine(
            lines,
            Strings.Cli_DdlDialectSwitchUnconverted,
            to.Name,
            result.Plan.Unconverted.Select(c =>
                $"{ColumnName(c)} ({SqlComment.Sanitize(c.OldType)})"
            )
        );
        AddNamedLine(
            lines,
            Strings.Cli_DdlDialectSwitchPrecisionCapped,
            DiagramTypeConverter.CappedPrecision.ToString(
                System.Globalization.CultureInfo.InvariantCulture
            ),
            result.Plan.Converted.Where(c => c.PrecisionCapped).Select(ColumnNameAndTypes)
        );
        AddNamedLine(
            lines,
            Strings.Cli_DdlDialectSwitchMadeNullable,
            to.Name,
            result.Plan.Converted.Where(c => c.MakeNullable).Select(ColumnName)
        );
        AddNamedLine(
            lines,
            Strings.Cli_DdlDialectSwitchIdentityRemoved,
            to.Name,
            result.RemovedIdentityMarks
        );
        AddNamedLine(
            lines,
            Strings.Cli_DdlDialectSwitchAutoNumberLost,
            to.Name,
            result.Plan.Converted.Where(c => c.AutoNumberLost).Select(ColumnNameAndTypes)
        );

        return lines;
    }

    /// <summary>名指す列があるときだけ、種類の行を足す</summary>
    private static void AddNamedLine(
        List<string> lines,
        string format,
        string argument,
        IEnumerable<string> names
    )
    {
        var list = names.ToList();

        if (list.Count > 0)
        {
            lines.Add(string.Format(format, argument, string.Join(", ", list)));
        }
    }

    /// <summary>「テーブル.列 (変換前の型 -> 変換後の型)」の形の名前</summary>
    private static string ColumnNameAndTypes(ColumnTypeConversion conversion) =>
        $"{ColumnName(conversion)} ({SqlComment.Sanitize(conversion.OldType)} -> {SqlComment.Sanitize(conversion.NewType ?? string.Empty)})";

    /// <summary>「テーブル.列」の形の名前（ファイル由来の任意文字列なので、1 行に収まるよう改行・制御文字を畳む）</summary>
    private static string ColumnName(ColumnTypeConversion conversion) =>
        $"{SqlComment.Sanitize(conversion.TableName)}.{SqlComment.Sanitize(conversion.ColumnName)}";
}
