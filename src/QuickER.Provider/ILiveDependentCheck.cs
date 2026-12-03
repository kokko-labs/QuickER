using System.Collections.Generic;

namespace QuickER.Provider;

/// <summary>DB のビュー・トリガー・索引（図の外の物）が、同期後の表の形でも読める・発火できる・作り直せるかを試す</summary>
/// <remarks>
/// <para>
/// 取込はビューもトリガーも索引も図に入れないので、計画は図からはそれらを知らない。テーブル再構築の方言（SQLite）でそれらが参照する
/// 列・表を同期が消すと、ビューは読めなくなり、トリガーは発火したときに断られるようになり（作り直しはトリガーの本文を検証しない）、
/// 作り直す表の索引は作り直しの途中で作れずに同期が巻き戻る。計画の段でその変更を外すために、取込がこの入口を
/// <see cref="SchemaImportResult.LiveDependentCheck"/> で持ち帰り、計画が <see cref="SyncPlanContext.LiveDependentCheck"/> で使う。
/// 実装は方言が持つ（SQL を解析せず、DB 自身に試させる）。持ち帰らない方言では <c>null</c> のまま＝計画は何もしない。
/// </para>
/// <para>
/// ビューが読めるかは、表の列の名前の集合と表の有無だけで決まる（型・主キー・NOT NULL・列順・制約の変化ではビューは読めなくならない。
/// 列を位置で読むビュー・トリガーが読めるまま別の列を指す形は <see cref="ILiveDependentCheck.PositionalDependentsOf"/> と
/// <see cref="ILiveDependentCheck.ViewsReadingOtherColumnsAfter"/> で見る）ので、
/// 入力は表ごとの同期後の列名と、どの表を作り直すかにする（作り直しは図に無い列の属性〔照合順序〕を落とすので、照合順序つきの
/// キーを的にする <c>ON CONFLICT</c> のトリガーは作り直しでだけ壊れる。列の追加だけなら作り直さない）。トリガーも、作り直しで壊れるのは
/// 同じ変化だけ（型の変更では壊れない）。索引を壊すのは、
/// 索引が読む列（列の並び・式・部分索引の <c>WHERE</c>）を消す変化だけ。ただしトリガーは表のキーにも頼る（<c>ON CONFLICT</c> の的）ので、
/// 実装は残る列でできたキーを置き換えの表へ写す。同じ同期が主キー・一意制約を変える形は試さない（実行器の同期の前後の比較が巻き戻して
/// 名指しする）。
/// </para>
/// </remarks>
public interface ILiveDependentCheck
{
    /// <summary>
    /// 同期前は読めて（発火できて・作れて）、同期後の表の形では読めなくなるビュー・発火できなくなるトリガー・作り直せなくなる索引の名前を返す
    /// </summary>
    /// <param name="tablesAfterSync">
    /// 列の名前の集合が変わる live の表 → 同期後の列名（<c>null</c> は表の削除）。ここに無い表は同期の前後で変わらないとみなす
    /// </param>
    /// <param name="rebuiltTables">
    /// この同期で作り直す live の表（製品の再構築の合成と同じ判定。<see cref="QuickER.Model.SchemaNames.Comparer"/> で引く）。
    /// 作り直す表は作り直しの形（図に無い列の属性を落とす）で、作り直さない表は列の追加・表の削除の文そのもので試す
    /// </param>
    /// <returns>
    /// 読めなくなるビュー・発火できなくなるトリガー・作り直せなくなる索引の名前（それぞれ序数の昇順）。試せなかった表・ビュー・トリガー・
    /// 索引（同期の前から写しで作れない物）は数えない（実行器が最後に拾う）。消した表のトリガー・索引は表と一緒に消えるので数えない。
    /// 同期の文（列の追加・作り直しの置き換え）を写しで試せなかった表は、その表を読む・書くビュー・トリガーとその表のトリガーを全部数える（保守側）
    /// </returns>
    LiveDependentBreaks DependentsBrokenBy(
        IReadOnlyDictionary<string, IReadOnlyList<string>?> tablesAfterSync,
        IReadOnlySet<string> rebuiltTables
    );

    /// <summary>
    /// 表の列を位置で読み書きするビュー・トリガー（列の数が変わると読めなくなる・発火できなくなる物）の名前を返す
    /// </summary>
    /// <param name="table">live の表（計画の名前）</param>
    /// <returns>
    /// 位置で読み書きするビュー・トリガーの名前（それぞれ序数の昇順）。同期の前から写しで読めない・発火できない物は数えない。
    /// 写しでその表の列の数を変えられなければ、その表を読む・書くビュー・トリガーを全部数える（保守側）
    /// </returns>
    /// <remarks>
    /// <para>
    /// 列の並びを書いた <c>SELECT *</c> のビュー・列の並びの無い <c>INSERT</c>・<c>INSERT … SELECT *</c> は、列を名前でなく位置で対応付ける。
    /// 同期が列の数を変えずに残る列の位置を動かす（並べ替え・真ん中の列の名前の変更）と、それらは読める・発火できるまま別の列を指すので、
    /// <see cref="DependentsBrokenBy"/> では見つからない。計画はこの答えで、位置を動かす変更を外す。
    /// </para>
    /// <para>
    /// 実装は SQL を解析せず、写しでその表の末尾へ列を 1 本足して、新しく読めなくなる・発火できなくなる物を数える（列の数で断られる物が、
    /// 位置で読み書きする物）。列の番号で並べる <c>ORDER BY 2</c> のような <c>SELECT *</c> のビューは列を足しても断られないので数えない。
    /// </para>
    /// </remarks>
    PositionalDependents PositionalDependentsOf(string table);

    /// <summary>
    /// 同期の前後の両方で読めて、出力の列が同期の後も残る別の列を読むようになるビューの名前を返す
    /// </summary>
    /// <param name="tablesAfterSync">
    /// 列の名前の集合が変わる live の表 → 同期後の列名（<c>null</c> は表の削除。<see cref="DependentsBrokenBy"/> と同じ）
    /// </param>
    /// <param name="rebuiltTables">この同期で作り直す live の表（<see cref="DependentsBrokenBy"/> と同じ）</param>
    /// <returns>
    /// 別の列を読むようになるビューと、同期の前にそのビューの出力の列が読む表（ビューの名前の序数の昇順）。同期の前から写しで読めない物と、
    /// 同期の後に読めなくなる物（<see cref="DependentsBrokenBy"/> の答え）は数えない
    /// </returns>
    /// <remarks>
    /// <para>
    /// 列の並びを書いた <c>SELECT *</c> のビューが複数の表を読むと、表をまたいで列の数が打ち消し合う変更（ある表の列の削除と別の表の列の
    /// 追加）の後も読めるまま、後ろの表の列を 1 つずつずれて読む。どの表の中でも残る列の番号は動かないので、
    /// <see cref="PositionalDependentsOf"/> を位置が動く表に照らすだけでは見つからない。計画はこの答えで、そのビューを位置で読む表の
    /// 列の名前を変える変更を外す。
    /// </para>
    /// <para>
    /// 実装は SQL を解析せず、写しで計画全体の同期後の形を作る前後で、ビューの出力の列ごとの元の列（表と列）を DB 自身に読ませて比べる。
    /// 出力の列は位置でなく名前と同じ名前の中の何番目かで組む（列の並びの無い <c>SELECT *</c> は読むたびに表の今の列へ展開し直すので、
    /// 位置は表に従って動くが、同じ名前の出力の列は同じ元の列を読む）。元の列が同期で消えた出力の列・同期の前に式の列だった出力の列・
    /// 片方にしか無い出力の列は比べない（同期の前に残る元の列を読み、同期の後に式の列になった出力の列は数える）。トリガーは発火させないと値の対応が分からないので判定しない（表をまたいで打ち消し合う変更でトリガーの位置の書き込みが
    /// ずれる形は判定しない）。
    /// </para>
    /// </remarks>
    IReadOnlyList<ViewReadingOtherColumns> ViewsReadingOtherColumnsAfter(
        IReadOnlyDictionary<string, IReadOnlyList<string>?> tablesAfterSync,
        IReadOnlySet<string> rebuiltTables
    );
}

/// <summary>
/// 同期の後に別の列を読むようになるビュー（<see cref="ILiveDependentCheck.ViewsReadingOtherColumnsAfter"/> の答えの 1 つ）
/// </summary>
/// <param name="View">ビューの名前</param>
/// <param name="Tables">同期の前にビューの出力の列が読む表（DB の綴り・序数の昇順・重複なし）</param>
public sealed record ViewReadingOtherColumns(string View, IReadOnlyList<string> Tables);

/// <summary>表の列を位置で読み書きするビュー・トリガー（<see cref="ILiveDependentCheck.PositionalDependentsOf"/> の答え）</summary>
/// <param name="Views">位置で読むビューの名前（序数の昇順）</param>
/// <param name="Triggers">位置で読み書きするトリガーの名前（序数の昇順）</param>
public sealed record PositionalDependents(
    IReadOnlyList<string> Views,
    IReadOnlyList<string> Triggers
)
{
    /// <summary>どれも無い</summary>
    public bool IsEmpty => Views.Count == 0 && Triggers.Count == 0;
}

/// <summary>
/// 同期後の表の形で読めなくなるビュー・発火できなくなるトリガー・作り直せなくなる索引（<see cref="ILiveDependentCheck.DependentsBrokenBy"/> の答え）
/// </summary>
/// <param name="Views">読めなくなるビューの名前（序数の昇順）</param>
/// <param name="Triggers">発火できなくなるトリガーの名前（序数の昇順）</param>
/// <param name="Indexes">作り直せなくなる索引の名前（序数の昇順）</param>
public sealed record LiveDependentBreaks(
    IReadOnlyList<string> Views,
    IReadOnlyList<string> Triggers,
    IReadOnlyList<string> Indexes
)
{
    /// <summary>どれも無い</summary>
    public bool IsEmpty => Views.Count == 0 && Triggers.Count == 0 && Indexes.Count == 0;
}
