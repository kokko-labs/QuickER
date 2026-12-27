namespace QuickER.Tests.TestSupport;

/// <summary>
/// プロセス全体の設定（生成ランタイムの静的なプロパティ〔例：<c>EditModelUniquenessValidator.ValueComparer</c>〕と
/// 環境変数）を変えて戻すテストを、ほかのテストと並列に走らせないためのコレクション
/// </summary>
/// <remarks>
/// <para>
/// 設定はフィクスチャの名前空間ごとに 1 つで、同じフィクスチャの EditModel を検証するほかのテストのクラスが並列に走ると、
/// 変えている間の設定をそのテストが読んで結果が変わる（try/finally で戻すだけでは、クラスの並列実行の窓を塞げない）。
/// 静的な文言の差し替えのように、ほかのテストが読まない名前空間へ分けられないものをここに入れる。
/// </para>
/// <para>
/// 環境変数はプロセスに 1 組で、変えている間にほかのテストが起動した子プロセスへ、変えた値が渡る。
/// </para>
/// <para>
/// <c>DisableParallelization</c> のコレクションは、並列のテストが全部終わってから単独で走る。
/// </para>
/// </remarks>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ProcessWideSettingTestCollection
{
    /// <summary>コレクション名</summary>
    public const string Name = "ProcessWideSetting";
}
