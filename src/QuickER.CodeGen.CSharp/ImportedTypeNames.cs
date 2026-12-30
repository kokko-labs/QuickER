namespace QuickER.CodeGen.CSharp;

/// <summary>図から決まる型の名前の、生成物のファイルごとの書き方（単純名ではその型に当たらないときだけ <c>global::</c> で修飾する）</summary>
/// <remarks>
/// <para>
/// 名前空間が分かれる出力では、図から決まる型を <c>using</c> で取り込んで書くファイルがある。取り込んだ型は、同じファイルの <c>using</c> が
/// 取り込む標準ライブラリやパッケージの型と同じ名前なら、どちらか決まらない（CS0104）。射影の結果型は利用者が付ける名前なので <c>using</c> の
/// 型のどれとも重なり、値オブジェクトの型は説明書の変換のファイルで <c>JsonValue</c> と重なる。外側の名前空間の途中の語と同じ名前の型も、
/// 名前空間のほうに当たる（CS0118）。
/// </para>
/// <para>
/// 型を宣言する名前空間の中（自身か入れ子）に書くファイルでは、<c>using</c> の型より先に図の型が見つかるので、単純名のまま書く。いつも
/// 修飾すると、名前空間が 1 つの出力まで全部変わる。
/// </para>
/// <para>
/// ここを通すのは、名前が利用者の自由になる射影の結果型と、説明書の変換の表に書く型だけ。ほかの所に書く図の型（末尾が <c>Entity</c>・
/// <c>EditModel</c> などに決まっている型）が <c>using</c> の型と重ならないことは、名前の総当たりが計算して確かめる。
/// </para>
/// </remarks>
/// <param name="options">生成オプション（ファイルの分け方と名前空間を決める）</param>
internal sealed class ImportedTypeNames(CodeGenerationOptions options)
{
    private readonly Lazy<IReadOnlyList<GeneratedFileSpec>> _specs = new(() =>
        GeneratedFilePlanner.Plan(options)
    );

    /// <summary>型の名前の書き方</summary>
    /// <param name="typeName">型の単純名</param>
    /// <param name="declaredIn">型を宣言するバケット</param>
    /// <param name="writtenIn">同じ文を書くバケット（1 つのファイルでも単純名が通らなければ修飾する）</param>
    public string Of(
        string typeName,
        GenerationBucket declaredIn,
        params GenerationBucket[] writtenIn
    )
    {
        // 契約と方言別の実装は同じバケットの別のスペックで、型を宣言するのは先に並ぶ契約の側
        var declaring = _specs
            .Value.First(spec => spec.EmitSchemaDependent && spec.Buckets.Contains(declaredIn))
            .NamespaceName;
        var namespaces = _specs.Value.Select(spec => spec.NamespaceName).Distinct().ToList();

        return _specs
            .Value.Where(spec => spec.EmitSchemaDependent && writtenIn.Any(spec.Buckets.Contains))
            .All(spec =>
                NamespaceLookup
                    .Find(spec.NamespaceName, [declaring], typeName, namespaces)
                    .ReachesDeclaring
            )
            ? typeName
            : $"global::{declaring}.{typeName}";
    }
}
