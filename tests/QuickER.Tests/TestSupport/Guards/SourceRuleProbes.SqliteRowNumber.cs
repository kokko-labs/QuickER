namespace QuickER.Tests.TestSupport.Guards;

/// <summary>規則の自己検査の表：生成テンプレートの SQL の行の番号の別名</summary>
internal static partial class SourceRuleProbes
{
    private static IEnumerable<SourceRuleProbe> SqliteRowNumber() =>
        [
            // 3 つの別名・大文字・1 語だけの文字列・補間の文字列を拾い、コメント・パラメータ・行の名指し・ほかの語の一部・
            // 文字列の外の変数の名前は拾わない
            new SourceRuleProbe(
                "template-sqlite-row-number-alias-forms",
                "template-sqlite-row-number-alias",
                [
                    new ProbeFile(
                        "Probe.scriban",
                        """
                        internal static class First
                        {
                            /// Reads "SELECT rowid FROM t".
                            // "SELECT rowid FROM t"
                            var sql = $"SELECT rowid, {column} IS NULL FROM {table}";
                            var other = "SELECT OID FROM t WHERE _rowid_ = @rowid";
                            var name = child is null ? "rowid" : key;
                            var key = "rowid:" + rowid;
                            var part = "SELECT rowid_x, void, last_insert_rowid() FROM t";
                        }
                        internal sealed class Second
                        {
                            var sql = " WHERE t.rowid = $rowid";
                        }
                        """,
                        "First: rowid",
                        "First: OID",
                        "First: _rowid_",
                        "First: rowid",
                        "Second: rowid"
                    ),
                ]
            ),
        ];
}
