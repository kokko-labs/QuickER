using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace QuickER.CodeGen.CSharp;

/// <summary>
/// テーブル名・カラム名を C# の識別子へ変換するコンバーター
/// </summary>
/// <remarks>
/// 命名変換規則:
/// <list type="bullet">
/// <item><description>クラス名: テーブル名を単数形化 → PascalCase 化 → 用途別サフィックス（Entity / EditModel / Mapper）を付与。既に同サフィックスで終わる場合は重複付与しない</description></item>
/// <item><description>プロパティ名: カラム名を PascalCase 化する。生成識別子は先頭が必ず大文字（または <c>_</c>）になるため、小文字綴りしかない C# キーワードとは構造的に衝突せず、<c>@</c> エスケープ機構は持たない</description></item>
/// <item><description>ナビゲーション名: コレクションは複数形、単一参照は単数形のテーブル名を PascalCase 化する。同じ 2 表の間に複数のリレーションがあるときと、自己参照の表の親参照は外部キー列由来の役割名を使う（<see cref="ToRoleName"/>。組み立ては <c>CSharpGenerationModelBuilder.ResolveNavigationNames</c>）</description></item>
/// <item><description>PascalCase 化: 単語分割（区切り文字・大小文字境界・数字境界・大文字小文字の無い文字の並びの境界）後、各単語を先頭大文字化して連結。漢字・かな等はそのまま残す（例: "顧客ID" → "顧客Id"）。空になる場合は "Generated"、先頭が数字の場合は <c>_</c> を前置する</description></item>
/// <item><description>単数形化・複数形化: 英語の簡易規則のみ対応（ies⇔y、末尾 s の増減）。不規則変化は対象外</description></item>
/// </list>
/// </remarks>
internal sealed partial class CSharpNameConverter
{
    // C# キーワードの @ エスケープ判定は持たない。ToPascalCase の出力は先頭が必ず大文字
    // （有効単語ゼロなら "Generated"、数字始まりなら "_" 前置）になる一方、C# キーワードは
    // すべて小文字綴りのため、生成識別子がキーワードと一致することは構造的に起きない。
    // 小文字のまま識別子を出す経路を将来追加する場合は、その経路側でエスケープを実装すること。

    /// <summary>テーブル名からエンティティクラス名を生成する（例: "order_items" → "OrderItemEntity"）</summary>
    public string ToEntityClassName(string tableName) =>
        EnsureSuffix(ToPascalCase(Singularize(tableName)), "Entity");

    /// <summary>テーブル名から EditModel クラス名を生成する（例: "order_items" → "OrderItemEditModel"）</summary>
    public string ToEditModelClassName(string tableName) =>
        EnsureSuffix(ToPascalCase(Singularize(tableName)), "EditModel");

    /// <summary>テーブル名から Mapper クラス名を生成する（例: "order_items" → "OrderItemMapper"）</summary>
    public string ToMapperClassName(string tableName) =>
        EnsureSuffix(ToPascalCase(Singularize(tableName)), "Mapper");

    /// <summary>カラム名からプロパティ名を生成する（例: "customer_id" → "CustomerId"）</summary>
    public string ToPropertyName(string columnName) => ToPascalCase(columnName);

    /// <summary>
    /// カラム名から値オブジェクト（Value Object）のクラス名を生成する（例: "customer_id" → "CustomerIdValue"）
    /// </summary>
    /// <remarks>
    /// 列名（正規化 Pascal）でグローバルに共有する VO のため、名前はカラム名のみから決まる（テーブル名を含めない）。
    /// 末尾に "Value" を付けるためキーワード衝突は起きない（@ エスケープ不要）。
    /// </remarks>
    public string ToValueObjectClassName(string columnName) => ToPascalCase(columnName) + "Value";

    /// <summary>カラム名を VO 共有キー（正規化 Pascal 名）へ変換する。同名判定・グルーピングに使う</summary>
    public string ToColumnKey(string columnName) => ToPascalCase(columnName);

    /// <summary>テーブル名から DbContext の DbSet プロパティ名を生成する（例: "order_items" → "OrderItems"）</summary>
    /// <remarks>単数形化してから複数形化することで、テーブル名の表記ゆれ（単数/複数）に依らず一定の複数形にする。</remarks>
    public string ToDbSetName(string tableName) => ToPascalCase(Pluralize(Singularize(tableName)));

    /// <summary>
    /// テーブル名からナビゲーションプロパティ名を生成する
    /// </summary>
    /// <param name="tableName">参照先のテーブル名</param>
    /// <param name="collection">コレクションナビゲーション（1対多の「多」側）かどうか。true なら複数形、false なら単数形にする</param>
    public string ToNavigationName(string tableName, bool collection) =>
        collection
            ? ToPascalCase(Pluralize(Singularize(tableName)))
            : ToPascalCase(Singularize(tableName));

    /// <summary>
    /// 外部キー列名から、そのリレーションの役割名を生成する（例: "ship_customer_id" → "ShipCustomer"）
    /// </summary>
    /// <param name="foreignKeyColumnName">子側の外部キー列名</param>
    /// <param name="principalTableName">参照先（親）のテーブル名</param>
    /// <remarks>
    /// 列名の PascalCase から末尾の語 <c>Id</c> を除いたもの。末尾が <c>Id</c> でない列・除くと空になる列は
    /// 「列名＋親の単数形」にする（例: "shipper" → "ShipperCustomer"）。列名そのままにすると、子側の
    /// 列プロパティと同じ名前になるため。同じ 2 表の間に複数のリレーションがあるときと、自己参照の表の親参照に使う。
    /// </remarks>
    public string ToRoleName(string foreignKeyColumnName, string principalTableName)
    {
        var words = TokenizeWords(foreignKeyColumnName).ToList();

        if (words.Count > 1 && string.Equals(words[^1], "id", StringComparison.OrdinalIgnoreCase))
        {
            return ToPascalCase(string.Join("_", words.Take(words.Count - 1)));
        }

        return ToPascalCase(foreignKeyColumnName) + ToPascalCase(Singularize(principalTableName));
    }

    /// <summary>
    /// 文字列を PascalCase の識別子へ変換する
    /// </summary>
    /// <remarks>
    /// 単語ごとに小文字化してから先頭のみ大文字化するため、連続大文字の頭字語も "Id" のような表記になる。
    /// 有効な単語が一つもない場合は "Generated"、先頭が数字になる場合は <c>_</c> を前置して識別子として成立させる。
    /// </remarks>
    private static string ToPascalCase(string value)
    {
        var builder = new StringBuilder();

        foreach (var part in TokenizeWords(value))
        {
            var textInfo = CultureInfo.InvariantCulture.TextInfo;
            var lower = part.ToLowerInvariant();
            builder.Append(textInfo.ToTitleCase(lower));
        }

        var result = builder.Length == 0 ? "Generated" : builder.ToString();
        return char.IsDigit(result[0]) ? "_" + result : result;
    }

    /// <summary>指定サフィックスで終わらない場合のみサフィックスを付与する</summary>
    private static string EnsureSuffix(string value, string suffix) =>
        value.EndsWith(suffix, StringComparison.Ordinal) ? value : value + suffix;

    /// <summary>
    /// テーブル名を簡易規則で単数形化する
    /// </summary>
    /// <remarks>
    /// 規則: 末尾 "ies" → "y"（categories → category）、末尾 "s"（"ss" を除く）→ 除去（orders → order）。
    /// 不規則変化（people 等）には対応しない。判定前に単語分割して "_" 連結した正規化形へ変換する。
    /// </remarks>
    private static string Singularize(string value)
    {
        var pascal = ToSimpleToken(value);

        if (pascal.EndsWith("ies", StringComparison.OrdinalIgnoreCase) && pascal.Length > 3)
        {
            return pascal[..^3] + "y";
        }

        return
            pascal.EndsWith("s", StringComparison.OrdinalIgnoreCase)
            && !pascal.EndsWith("ss", StringComparison.OrdinalIgnoreCase)
            && pascal.Length > 1
            ? pascal[..^1]
            : pascal;
    }

    /// <summary>
    /// 単語を簡易規則で複数形化する
    /// </summary>
    /// <remarks>規則: 末尾 "y" → "ies"（category → categories）、既に "s" で終わる場合はそのまま、それ以外は "s" を付与する。</remarks>
    private static string Pluralize(string value)
    {
        if (value.EndsWith("y", StringComparison.OrdinalIgnoreCase) && value.Length > 1)
        {
            return value[..^1] + "ies";
        }

        return value.EndsWith("s", StringComparison.OrdinalIgnoreCase) ? value : value + "s";
    }

    /// <summary>単語分割した結果を "_" で連結し、単数形化の判定に使う正規化形へ変換する</summary>
    private static string ToSimpleToken(string value) => string.Join("_", TokenizeWords(value));

    /// <summary>
    /// 文字列を識別子の構成単語へ分割する
    /// </summary>
    /// <remarks>
    /// まず記号・空白などの非英数字で分割し、各断片をさらに PascalCase 境界
    /// （大文字小文字の切り替わり・頭字語の終わり・数字の並び）で分割する。
    /// 例: "order_itemsV2" → ["order", "items", "V", "2"]。
    /// 大文字小文字の区別を持たない文字（漢字・かな等）の並びもそれ自身を 1 語とし、頭字語はその手前で終わる
    /// （例: "顧客ID" → ["顧客", "ID"]・"注文ID顧客" → ["注文", "ID", "顧客"]）。
    /// 断片はこの 4 種類の語で隙間なく覆われる＝どの文字も捨てない。捨てると "顧客ID" と "注文ID" が
    /// どちらも "Id" になり、別の列・表が同じ名前を名乗る。
    /// </remarks>
    private static IEnumerable<string> TokenizeWords(string value)
    {
        foreach (
            var part in WordSplitRegex()
                .Split(value.Trim())
                .Where(part => !string.IsNullOrWhiteSpace(part))
        )
        {
            foreach (Match match in PascalCaseWordRegex().Matches(part))
            {
                yield return match.Value;
            }
        }
    }

    /// <summary>非英数字（記号・空白等）の並びを単語区切りとして検出する正規表現</summary>
    [GeneratedRegex(@"[^\p{L}\p{Nd}]+", RegexOptions.CultureInvariant)]
    private static partial Regex WordSplitRegex();

    /// <summary>
    /// 断片内の単語（頭字語・通常単語・数字列・大文字小文字の無い文字の並び）を検出する正規表現
    /// </summary>
    /// <remarks>
    /// 断片は文字（<c>\p{L}</c>）と数字（<c>\p{Nd}</c>）だけからなるため、最後の選択肢
    /// （大文字・小文字・数字以外＝漢字・かな等）で全文字が覆われる。
    /// </remarks>
    [GeneratedRegex(
        @"\p{Lu}+(?=\p{Lu}\p{Ll}|[^\p{Lu}\p{Ll}]|$)|\p{Lu}?\p{Ll}+|\p{Nd}+|[^\p{Lu}\p{Ll}\p{Nd}]+",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex PascalCaseWordRegex();
}
