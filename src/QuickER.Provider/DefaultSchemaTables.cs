using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider.Sync.Steps;

namespace QuickER.Provider;

/// <summary>図の表と DB の表を組にする規則（既定のスキーマを付けて書いた図の名前を、DB の取込が返す名前へ読み替える）</summary>
/// <remarks>
/// <para>
/// DB の取込は既定のスキーマ（<see cref="SyncDialectCapabilities.UnqualifiedTableSchema"/>。SQL Server は <c>dbo</c>・PostgreSQL は
/// <c>public</c>）の表をスキーマなしの名前で返す。図に <c>dbo.Orders</c> と書いた表は DB の <c>Orders</c> と同じ表なので、同期の差分と
/// DB の取り直しのマージがここの 1 つの規則で組む。写すと、同期では同じ表・取り直しでは別の表という食い違いができる。
/// </para>
/// <para>
/// 読み替えるのは図の名前だけ。DB の側の名前にスキーマが付いていれば、それは既定でないスキーマか名前に <c>.</c> を含む表で、
/// 外すと別の表と組む。
/// </para>
/// </remarks>
internal static class DefaultSchemaTables
{
    /// <summary>既定のスキーマを外した表の名前（既定のスキーマの付いた名前でなければ、図へ保存する形のまま）</summary>
    /// <param name="tableName">図の表の名前</param>
    /// <param name="defaultSchema">既定のスキーマ（名前を宣言しない方言は <c>null</c>＝外さない）</param>
    /// <remarks>外した残りに <c>.</c> がある名前は外さない（<c>dbo.a.b</c> は表 <c>a.b</c> で、外すとスキーマ <c>a</c> の表 <c>b</c> に読める）。</remarks>
    public static string WithoutDefaultSchema(string tableName, string? defaultSchema)
    {
        var stored = SchemaNames.ToStoredForm(tableName);
        var (schema, name) = SchemaQualifiedName.Split(stored);

        return
            defaultSchema is not null
            && schema is not null
            && SchemaNames.AreSame(schema, defaultSchema)
            && !SchemaQualifiedName.IsQualified(name)
            ? name
            : stored;
    }

    /// <summary>SQL に書く表の名前（修飾の無い図の名前にだけ、スキーマを前に付ける）</summary>
    /// <param name="tableName">図の表の名前</param>
    /// <param name="schema">修飾の無い表のスキーマ（付けないなら <c>null</c>）</param>
    public static string WrittenName(string tableName, string? schema) =>
        SchemaQualifiedName.IsQualified(tableName)
            ? tableName
            : SyncStep.WrittenTableName(schema, tableName);

    /// <summary>図の表と DB の表の組（書いたとおりの名前で先に組み、残りを既定のスキーマを外した名前で組む）</summary>
    /// <param name="diagramTables">図の表</param>
    /// <param name="databaseTables">DB の表</param>
    /// <param name="defaultSchema">既定のスキーマ（名前を宣言しない方言は <c>null</c>）</param>
    /// <remarks>
    /// 各段の規則は <see cref="NameLookup{T}"/>。2 段に分けるのは、図に <c>Orders</c> と <c>dbo.Orders</c> の両方があるときに、
    /// 綴りどおりの表が組むため（1 段で比べると同じ名前が 2 つになり、どちらも組まない）。
    /// </remarks>
    public static List<(Entity Diagram, Entity Database)> Match(
        IReadOnlyList<Entity> diagramTables,
        IReadOnlyList<Entity> databaseTables,
        string? defaultSchema
    )
    {
        var pairs = NameMatching.Match(
            diagramTables,
            databaseTables,
            table => SchemaNames.ToStoredForm(table.TableName),
            table => SchemaNames.ToStoredForm(table.TableName)
        );

        if (defaultSchema is null)
        {
            return pairs;
        }

        var paired = pairs
            .SelectMany(pair => new[] { pair.Left, pair.Right })
            .ToHashSet<Entity>(ReferenceEqualityComparer.Instance);
        pairs.AddRange(
            NameMatching.Match(
                diagramTables.Where(table => !paired.Contains(table)).ToList(),
                databaseTables.Where(table => !paired.Contains(table)).ToList(),
                table => WithoutDefaultSchema(table.TableName, defaultSchema),
                table => SchemaNames.ToStoredForm(table.TableName)
            )
        );

        return pairs;
    }

    /// <summary>組になった表の、図での名前（図が既定のスキーマを付けていれば、その綴りを DB の表の名前の前に残す）</summary>
    /// <param name="diagramName">図の表の名前</param>
    /// <param name="databaseName">DB の表の名前</param>
    /// <param name="defaultSchema">既定のスキーマ（名前を宣言しない方言は <c>null</c>）</param>
    public static string NameInDiagram(
        string diagramName,
        string databaseName,
        string? defaultSchema
    )
    {
        var stored = SchemaNames.ToStoredForm(diagramName);
        var readThrough = !string.Equals(
            WithoutDefaultSchema(stored, defaultSchema),
            stored,
            StringComparison.Ordinal
        );

        // 名前に既定のスキーマと同じ前置きを含む DB の表は、綴りどおりに組んでいる（足すと前置きが 2 つになる）
        return readThrough && !SchemaQualifiedName.IsQualified(databaseName)
            ? $"{SchemaQualifiedName.Split(stored).Schema}.{databaseName}"
            : databaseName;
    }
}
