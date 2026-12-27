using System.Text.RegularExpressions;

namespace QuickER.Tests.TestSupport.Guards;

/// <summary>ソースの規則の表：生成テンプレートの SQL が、SQLite の行の番号を別名の名前で直に書かない</summary>
/// <remarks>
/// SQLite の行の番号の別名（<c>rowid</c>・<c>oid</c>・<c>_rowid_</c>。大文字小文字を区別しない）は、同じ名前の列がある表では列を指し、
/// <c>WITHOUT ROWID</c> の表では使えない。直に書くと、別の行を読み書きするか、文が断られる。
/// </remarks>
internal static partial class SourceRules
{
    /// <summary>行の番号の別名を書いてよい 1 か所の理由</summary>
    private const string RowNumberOwner =
        "空いている別名を選ぶ 1 か所（FindRowNumberNameAsync の候補の一覧）";

    private static IEnumerable<SourceRule> SqliteRowNumber() =>
        [
            SourceRule.Forbid(
                "template-sqlite-row-number-alias",
                "生成テンプレートの SQL は、SQLite の行の番号の別名（rowid・oid・_rowid_）を直に書かず、その表で空いている別名を引く"
                    + "（同じ名前の列がある表では列を指し、別の行を読み書きする）",
                RuntimeTemplates,
                GuardFinder.File(GuardReader.Text, FindTemplateRowNumberAliases),
                new(
                    "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_04_RepositoryContractCore.scriban",
                    "SqliteRowAccess: _rowid_",
                    1,
                    RowNumberOwner
                ),
                new(
                    "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_04_RepositoryContractCore.scriban",
                    "SqliteRowAccess: rowid",
                    1,
                    RowNumberOwner
                ),
                new(
                    "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_04_RepositoryContractCore.scriban",
                    "SqliteRowAccess: oid",
                    1,
                    RowNumberOwner
                )
            ) with
            {
                // 範囲が blob の口を開く部品を読んでいること
                Floor = new(
                    GuardFinder.File(GuardReader.Text, FindTemplateBlobOpens),
                    1,
                    "SqliteBlob を開く所"
                ),
            },
        ];

    /// <summary>1 行の中の文字列リテラル（逐語・補間を含む。行をまたぐ文字列は、行ごとの引用符の組で読む）</summary>
    private static readonly Regex TemplateStringLiteral = new(
        @"""(?:[^""\\\r\n]|\\.)*""",
        RegexOptions.CultureInvariant
    );

    /// <summary>
    /// SQL の中の行の番号の別名（パラメータの <c>@rowid</c>・<c>$rowid</c>、行を名指す文字列の <c>rowid:</c>、ほかの語の一部は拾わない）
    /// </summary>
    private static readonly Regex RowNumberAlias = new(
        @"(?<![\w@$:])(?:_rowid_|rowid|oid)(?![\w:])",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase
    );

    /// <summary><c>SqliteBlob</c> を開く所</summary>
    private static readonly Regex TemplateBlobOpen = new(
        @"\bnew (?:Microsoft\.Data\.Sqlite\.)?SqliteBlob\(",
        RegexOptions.CultureInvariant
    );

    /// <summary>文字列リテラルの中の行の番号の別名（何かは「直前に宣言した型: 別名」。コメントの行は読まない）</summary>
    private static IEnumerable<GuardFinding> FindTemplateRowNumberAliases(GuardFile file)
    {
        var classes = TemplateClassDeclaration.Matches(file.Text);

        foreach (Match literal in TemplateStringLiteral.Matches(file.Text))
        {
            var lineStart = file.Text.LastIndexOf('\n', literal.Index) + 1;

            if (
                file
                    .Text.AsSpan(lineStart, literal.Index - lineStart)
                    .TrimStart()
                    .StartsWith("//", StringComparison.Ordinal)
            )
            {
                continue;
            }

            foreach (Match alias in RowNumberAlias.Matches(literal.Value))
            {
                var owner = classes.LastOrDefault(declared => declared.Index < literal.Index);
                yield return new GuardFinding(
                    $"{owner?.Groups[1].Value}: {alias.Value}",
                    file.LineAt(literal.Index)
                );
            }
        }
    }

    /// <summary><c>SqliteBlob</c> を開く所（空振りの検知の候補）</summary>
    private static IEnumerable<GuardFinding> FindTemplateBlobOpens(GuardFile file)
    {
        foreach (Match match in TemplateBlobOpen.Matches(file.Text))
        {
            yield return new GuardFinding("SqliteBlob", file.LineAt(match.Index));
        }
    }
}
