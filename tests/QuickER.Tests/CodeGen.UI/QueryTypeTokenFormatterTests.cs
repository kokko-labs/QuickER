using AwesomeAssertions;
using QuickER.CodeGen.UI;

namespace QuickER.Tests.CodeGen.UI;

/// <summary>
/// <see cref="QueryTypeTokenFormatter" />（シグネチャプレビュー用の簡易フォーマッタ）の
/// テーブル名 → Entity クラス名変換を検証するテストクラス
/// </summary>
/// <remarks>
/// 純粋な整形ロジックのため、境界値（空・空白・記号だけ・Entity で終わる名前）を中心に網羅する。
/// </remarks>
public class QueryTypeTokenFormatterTests
{
    /// <summary>テーブル名が PascalCase 化され Entity サフィックスが付くことを検証する（区切り文字で単語分割）</summary>
    [Theory(DisplayName = "テーブル名から Entity クラス名を生成する")]
    [InlineData("Order", "OrderEntity")]
    [InlineData("order", "OrderEntity")] // 先頭大文字化
    [InlineData("order_items", "OrderItemsEntity")] // アンダースコア区切りで単語分割
    [InlineData("customer profile", "CustomerProfileEntity")] // 空白区切り
    [InlineData("order-detail", "OrderDetailEntity")] // ハイフン区切り
    public void ToEntityClassName_PascalCasesAndAppendsSuffix(string tableName, string expected)
    {
        QueryTypeTokenFormatter.ToEntityClassName(tableName).Should().Be(expected);
    }

    /// <summary>既に Entity で終わる名前には重ねて付けないことを検証する（二重サフィックス防止）</summary>
    [Fact(DisplayName = "既に Entity で終わる名前は二重サフィックスにしない")]
    public void ToEntityClassName_AlreadyEndsWithEntity_NotDoubled()
    {
        QueryTypeTokenFormatter.ToEntityClassName("OrderEntity").Should().Be("OrderEntity");
    }

    /// <summary>空・空白のみのテーブル名は既定の <c>Entity</c> になることを検証する（分割語ゼロのフォールバック）</summary>
    [Theory(DisplayName = "空・空白・記号のみのテーブル名は Entity になる")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("___")] // 英数字を含まないと分割語ゼロ → 既定 Entity
    public void ToEntityClassName_EmptyOrSymbolOnly_ReturnsEntity(string tableName)
    {
        QueryTypeTokenFormatter.ToEntityClassName(tableName).Should().Be("Entity");
    }
}
