using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Model;

namespace QuickER.Provider;

/// <summary>
/// DDL 出力用に <see cref="UniqueConstraint"/> の制約名・構成列名を解決する共通ヘルパー（5 方言が共有する）
/// </summary>
/// <remarks>
/// 制約名がモデルに無い場合の合成規則は、外部キーの <c>FK_{子}_{親}</c>（<see cref="DdlGeneratorBase"/>）と
/// 対称に <c>UQ_{テーブル名}_{列名…}</c>（宣言順の連結）とする。規則そのものの正本は
/// <see cref="UniqueConstraint.SynthesizeName"/>（モデル側＝Provider を参照しない MCP ツールホストとも共有する）で、
/// ほかの制約の名前とぶつかるときに番号を足す解決は <see cref="ConstraintNames.ResolveUniqueConstraintNames"/>（図全体）と
/// <see cref="ConstraintNames.ResolveUniqueConstraintName"/>（1 つの制約だけ）が持つ。ここはそれを呼ぶだけ。
/// </remarks>
public static class UniqueConstraintNaming
{
    /// <summary>
    /// 制約名を解決する（名前があればそのまま、無ければ列構成から合成する。1 つの制約だけを範囲にするので、ほかの制約の
    /// 名前は避けない＝図全体を持つ呼び出しは <see cref="ConstraintNames.ResolveUniqueConstraintNames"/> の名前を渡す）
    /// </summary>
    /// <param name="constraintName">モデルが保持する制約名（未設定は <c>null</c> / 空）</param>
    /// <param name="tableName">対象テーブル名</param>
    /// <param name="columnNames">構成列名（宣言順）</param>
    /// <param name="limit">合成名に使う識別子の長さの上限（DDL・同期の方言の上限。経路は <see cref="ConstraintNames"/> の XmlDoc）</param>
    /// <returns>DDL へ出力する制約名（クォートは呼び出し側の責務）</returns>
    public static string Resolve(
        string? constraintName,
        string tableName,
        IReadOnlyList<string> columnNames,
        IdentifierLengthLimit limit
    ) => ConstraintNames.ResolveUniqueConstraintName(constraintName, tableName, columnNames, limit);

    /// <summary>エンティティの一意制約を「解決済み制約名 ＋ 宣言順の構成列名」へ展開する（その表だけを範囲にして名前を決める）</summary>
    /// <param name="entity">対象エンティティ</param>
    /// <param name="limit">合成名に使う識別子の長さの上限（DDL・同期の方言の上限）</param>
    /// <returns>DDL へ出力可能な一意制約の一覧（モデルの並び順を保つ）</returns>
    /// <remarks>
    /// 構成列が空の制約、およびエンティティ内で解決できないカラム ID を含む制約は黙って除外する
    /// （SQLite の同期再構築が壊れた参照を無視するのと同じ流儀。DDL 生成は編集操作ではないため
    /// 不整合を例外にせず、出力可能なものだけを出す）。
    /// </remarks>
    public static List<ResolvedUniqueConstraint> ResolveAll(
        Entity entity,
        IdentifierLengthLimit limit
    ) => ResolveAll(entity, null, limit);

    /// <summary>エンティティの一意制約を、図全体で決めた名前で展開する</summary>
    /// <param name="entity">対象エンティティ</param>
    /// <param name="names">
    /// <see cref="ConstraintNames.ResolveUniqueConstraintNames"/> が図全体で決めた名前。<c>null</c> ならその表だけを範囲にして
    /// 決める。辞書に無い制約（差分の後で組み直した定義など）は 1 つの制約だけを範囲にして決める
    /// </param>
    /// <param name="limit">合成名に使う識別子の長さの上限（DDL・同期の方言の上限）</param>
    /// <returns>DDL へ出力可能な一意制約の一覧（モデルの並び順を保つ）</returns>
    /// <remarks>除外規則（構成列が空・解決できない制約は黙って除外）は <see cref="ResolveAll(Entity, IdentifierLengthLimit)"/> と同じ。</remarks>
    public static List<ResolvedUniqueConstraint> ResolveAll(
        Entity entity,
        IReadOnlyDictionary<UniqueConstraint, string>? names,
        IdentifierLengthLimit limit
    )
    {
        names ??= ConstraintNames.ResolveUniqueConstraintNames([entity], [], limit);
        var resolved = new List<ResolvedUniqueConstraint>();

        foreach (var constraint in entity.UniqueConstraints)
        {
            if (!TryResolveColumnNames(entity, constraint, out var columnNames))
            {
                continue;
            }

            resolved.Add(
                new ResolvedUniqueConstraint(
                    names.TryGetValue(constraint, out var name)
                        ? name
                        : Resolve(constraint.Name, entity.TableName, columnNames, limit),
                    columnNames
                )
            );
        }

        return resolved;
    }

    /// <summary>一意制約の構成列 ID を、エンティティ内の列名（宣言順）へ解決する</summary>
    /// <param name="entity">構成列の解決に用いるエンティティ</param>
    /// <param name="constraint">対象の一意制約</param>
    /// <param name="columnNames">解決できた場合の構成列名（宣言順）。失敗時は空リスト</param>
    /// <returns>構成列が 1 つ以上あり、そのすべてを解決できたら <c>true</c></returns>
    /// <remarks>
    /// DDL 生成（<see cref="ResolveAll"/>）・差分計算（<see cref="SchemaDiffService"/>）・
    /// 実行計画（<see cref="SyncPlanner"/>）が同じ「解決できない制約は無かったことにする」規則を共有するため、
    /// 判定をここへ 1 本化する。
    /// </remarks>
    public static bool TryResolveColumnNames(
        Entity entity,
        UniqueConstraint constraint,
        out List<string> columnNames
    ) => constraint.TryResolveColumnNames(entity, out columnNames);

    /// <summary>
    /// 一意性・外部キーの支えの判定に使う列集合シグネチャを作る（列名は <see cref="SchemaNames.Key"/> で畳み、順序は問わない）
    /// </summary>
    /// <param name="columnNames">構成列名</param>
    /// <remarks>
    /// 「その列の組に一意性が課されているか」（候補キーの証明・外部キーを支えうるキー・外部キーの参照の列）を問う所が使う。
    /// 順序を無視するのは、一意性の意味が列の並びに依存しないため。「DB の同じ制約か」を問う所（差分の照合・残る一意制約の
    /// 重なり・主キーと同じ列の一意制約）は、並びで比べる <see cref="ColumnListSignature"/> を使う（5 方言とも並びだけが違う
    /// 一意制約を別の制約・索引として持つ）。
    /// 各列名は「長さ:名前」の形で連結する。区切り文字だけでつなぐと、区切り文字を含む列名 1 本（<c>a|b</c>）と
    /// 2 列（<c>a</c>, <c>b</c>）が同じシグネチャになる。
    /// </remarks>
    public static string ColumnSetSignature(IEnumerable<string> columnNames) =>
        string.Concat(
            columnNames
                .Select(SchemaNames.Key)
                .OrderBy(name => name, StringComparer.Ordinal)
                .Select(SignatureText.Part)
        );

    /// <summary>
    /// 「DB の同じ制約か」の判定に使う列の並びのシグネチャを作る（列名は <see cref="SchemaNames.Key"/> で畳み、宣言の並びのまま）
    /// </summary>
    /// <param name="columnNames">構成列名（一意制約は宣言の並び・主キーは実効順）</param>
    /// <remarks>
    /// 5 方言とも、列の並びだけが違う一意制約（<c>UNIQUE (a, b)</c> と <c>UNIQUE (b, a)</c>）と、主キーと並びの違う一意制約を
    /// 別の制約・索引として持つ（SQL Server・PostgreSQL・MySQL・Oracle はコンテナ、SQLite は実ファイルで確認）。同じ並びの扱いだけが
    /// 方言で違い、それは宣言（<see cref="SyncDialectCapabilities.SupportsUniqueConstraintOnPrimaryKey"/>・
    /// <c>CreateTableUniqueConstraints</c>）と方言に依らない規則が持つ。差分の照合・残る一意制約の重なり・主キーと同じ列の
    /// 一意制約の判定は、この署名（か <see cref="IsSameColumnList"/>）で比べる。
    /// </remarks>
    public static string ColumnListSignature(IEnumerable<string> columnNames) =>
        string.Concat(columnNames.Select(SchemaNames.Key).Select(SignatureText.Part));

    /// <summary>2 つの列名の並びが（大文字小文字を <see cref="SchemaNames"/> の規則で無視して）同じ並びか</summary>
    /// <param name="left">一方の構成列名</param>
    /// <param name="right">もう一方の構成列名</param>
    /// <remarks>判定の規則は <see cref="ColumnListSignature"/> の remarks。</remarks>
    public static bool IsSameColumnList(IEnumerable<string> left, IEnumerable<string> right) =>
        string.Equals(
            ColumnListSignature(left),
            ColumnListSignature(right),
            StringComparison.Ordinal
        );

    /// <summary>キーの構成列が、列の並びを同じ並びで先頭に持つか（外部キーがそのキーの索引を使えるか）</summary>
    /// <param name="keyColumns">キーの構成列名（並びのとおり）</param>
    /// <param name="leading">先頭にあるかを見る列名の並び</param>
    public static bool LeadsWith(IReadOnlyList<string> keyColumns, IReadOnlyList<string> leading) =>
        keyColumns.Count >= leading.Count
        && keyColumns.Take(leading.Count).SequenceEqual(leading, SchemaNames.Comparer);
}

/// <summary>DDL 出力用に解決済みの一意制約 1 件</summary>
/// <param name="Name">解決済みの制約名（モデルの名前、または合成名）</param>
/// <param name="ColumnNames">構成列名（宣言順）</param>
public sealed record ResolvedUniqueConstraint(string Name, IReadOnlyList<string> ColumnNames);
