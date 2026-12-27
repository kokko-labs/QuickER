using System.Collections.Generic;
using System.Linq;
using QuickER.Model;
using QuickER.Provider.Sync.Steps;

namespace QuickER.Provider;

/// <summary>
/// 主キー変更（<see cref="SchemaDiffKind.AlterPrimaryKey"/>）セクションのフェーズ
/// </summary>
/// <remarks>
/// <para>
/// 逐次 DDL 方言では主キー変更を「旧主キーの解除（<see cref="Drop"/>）」と「新主キーの付与（<see cref="Add"/>）」の
/// 2 セクションへ分割し、その間に列定義変更（<see cref="SchemaDiffKind.AlterColumn"/>）を挟む。旧主キー列の
/// NULL 許容化は主キー制約が残ったままでは失敗する（SQL Server Msg 5074 → 4922・Oracle ORA-01451 等）ため。
/// </para>
/// <para>
/// <see cref="None"/> は主キー変更以外の全セクション（既定値）。主キーを外す文は <see cref="Drop"/>、付ける文は
/// <see cref="Add"/> のセクションに入る（<see cref="StepSections"/>）。
/// </para>
/// </remarks>
public enum PrimaryKeyPhase
{
    /// <summary>フェーズの概念を持たないセクション（主キー変更以外の全種別）</summary>
    None = 0,

    /// <summary>旧主キー制約の解除フェーズ（列定義変更より前に置く）</summary>
    Drop,

    /// <summary>新主キー制約の付与フェーズ（列定義変更より後に置く）</summary>
    Add,
}

/// <summary>
/// 実行計画に付随する警告の種別
/// </summary>
/// <remarks>
/// 表示文言は持たない（言語中立）。GUI は自前の resx で整形し、スクリプト側で示す場合は英語で書く。
/// いずれも「実行を止めるほどの確実性は無いが、静かに壊れうる」ものを利用者へ伝えるための材料。
/// </remarks>
public enum SyncPlanWarningKind
{
    /// <summary>
    /// 参照先の主キーが変わる外部キーの参照先列が、同期後に候補キーでなくなりうる
    /// （逐次 DDL の方言では自動再作成が、テーブル再構築の方言では同期後の外部キー検査が実行時に失敗しうる）
    /// </summary>
    /// <remarks>
    /// 判定は「同期後に被参照列が候補キーであることを証明できたか」で行う（同期後の主キー、または同期後に
    /// 存在する一意制約と完全に一致するか）。証明できない構成でも一意インデックス等で実際には通ることがあり、
    /// 断定はできないため実行ブロックではなく警告に留める。
    /// </remarks>
    ForeignKeyRebuildMayLoseCandidateKey,

    /// <summary>
    /// 削除しようとしている一意制約が、既存の外部キーの被参照列そのものである
    /// （＝候補キーが失われ、外部キーが壊れる・削除が実行時に拒否されうる）
    /// </summary>
    /// <remarks>
    /// 主キーが同じ列を覆っていれば候補キーは保たれるが、その判定には同期後の主キー構成が要る。
    /// 過剰警告を許容して実行はブロックしない（<see cref="ForeignKeyRebuildMayLoseCandidateKey"/> と同じ方針）。
    /// </remarks>
    UniqueConstraintDropMayBreakForeignKey,

    /// <summary>
    /// テーブル再構築で、意味モデルが持たない属性（列の属性 <c>AUTOINCREMENT</c> / <c>DEFAULT</c> /
    /// <c>CHECK</c> / <c>COLLATE</c> / 生成列、制約の句 <c>ON CONFLICT</c> / <c>DEFERRABLE INITIALLY DEFERRED</c>、
    /// テーブルオプション <c>WITHOUT ROWID</c> / <c>STRICT</c>）が失われる
    /// </summary>
    /// <remarks>
    /// 再構築の <c>CREATE TABLE</c> はモデルから組み立て直すため、モデルに無い属性は再現されない
    /// （インデックス・トリガーは <see cref="SchemaAuxiliaryObject"/> が CREATE 文全文で温存しているのと対照的）。
    /// 検出は live の <c>CREATE TABLE</c> 文に対する文字列検査（<see cref="TableRebuildAttributeDetector"/>）で、
    /// 断定はできないため実行ブロックではなく警告に留める（他 2 種と同じ方針）。
    /// </remarks>
    TableRebuildDropsColumnAttribute,

    /// <summary>
    /// 列定義変更で外部キーの両端の列の型が同期後に一致しなくなるため、その外部キーを外し直さない
    /// （＝列定義変更・主キーの解除が依存エラーで失敗する）
    /// </summary>
    /// <remarks>
    /// 外部キーの両端の列の型変更を拒否する方言（SQL Server・MySQL）では、外部キーを外して列を変え、付け直す。
    /// 主キーの変更でも参照する外部キーを外して付け直す。ところが両端の型が食い違うと付け直しが必ず失敗し、DDL が
    /// 暗黙コミットされる方言では外部キーが消えたまま残る。そのため外さずに列定義変更・主キーの解除の時点で失敗させ
    /// （データも定義も変わらない）、両端の列を揃えるよう知らせる。食い違う外部キーが 1 本でもあれば、列の変更が必ず
    /// 失敗するので、ほかの外部キーも外し直さない。
    /// 選んだ外部キーの追加・作り直しが同期後に両端の型の食い違う外部キーになる場合も、同じ理由で計画から外して名指しする
    /// （作り直しは削除ごと外すので、外部キーは live の定義のまま残る。逐次 DDL の方言のみ）。
    /// 比較は <see cref="SyncDialectCapabilities.AreForeignKeyCompatibleTypes"/>（差分の型比較と同じ規則に加え、
    /// MySQL では同じ文字列型の長さだけの違いを許す）。
    /// </remarks>
    ForeignKeyColumnTypeMismatch,

    /// <summary>
    /// 選んだ項目が、選んでいない変更（表・列の追加、主キーの変更）に依存するため、その項目を計画から外した
    /// </summary>
    /// <remarks>
    /// 例: 選んでいない表・列の追加を前提にする外部キー・一意制約・主キー・説明の追加、選んでいない主キーの変更で
    /// 主キーから外れるはずの列を NULL 許容にする列の変更。そのまま実行すると、存在しない表・列を参照して失敗するか、
    /// 方言によっては黙って何もしない（SQLite の再構築）ので、外して名指しする。依存先を自動では選ばない
    /// （利用者が選ばなかった変更を入れることになるため）。
    /// </remarks>
    SelectedItemRequiresUnselectedItem,

    /// <summary>
    /// 選んだ外部キーの追加・作り直しの参照先の列が、同期後の主キーにも一意制約にもちょうど一致しない（列の集合で比べる）
    /// </summary>
    /// <remarks>
    /// 主キーの変更に伴う暗黙の付け直し（<see cref="ForeignKeyRebuildMayLoseCandidateKey"/>）と同じ証明を、利用者が選んだ
    /// 外部キーの追加・作り直し（作り直しは展開後の追加）に掛ける。証明できなくても取り込んでいない一意索引で通る
    /// 構成があるので、実行は止めずに警告に留める（追加は失敗しやすく、MySQL / Oracle の作り直しは外部キーが外れたまま
    /// 残り得る）。
    /// </remarks>
    ForeignKeyNotOnCandidateKey,

    /// <summary>
    /// 選んだ外部キーの追加・作り直しが参照アクション <c>SET DEFAULT</c> を使い、子の列に NOT NULL の列がある（SQL Server）
    /// </summary>
    /// <remarks>
    /// SQL Server は NOT NULL の子の列に DEFAULT 制約が無いと、この外部キーを作れない（エラー 1762）。図は列の既定値を
    /// 持たないので、DB 側の列に DEFAULT 制約があるかは分からない。あれば通るので、実行は止めずに警告に留める
    /// （<see cref="SyncDialectCapabilities.SetDefaultRequiresColumnDefault"/>）。
    /// </remarks>
    SetDefaultOnNotNullColumn,

    /// <summary>
    /// 参照アクション <c>SET NULL</c> の外部キーの子の列が、同期後に NOT NULL になる
    /// </summary>
    /// <remarks>
    /// <para>
    /// 対象は、選んだ外部キーの追加・作り直し（子の列の同期後の NULL 許容で見る）と、選んだ列の変更（主キーの変更に伴う暗黙の
    /// NOT NULL 化を含む）で子の列が NOT NULL になる DB の外部キー。
    /// </para>
    /// <para>
    /// <see cref="SyncDialectCapabilities.SetNullRequiresNullableChildColumn"/> が <c>true</c> の方言（SQL Server・MySQL）は
    /// この外部キーを作れないので、選んだ追加・作り直しを計画から外し（作り直しは削除ごと）、DB にある外部キーは外し直さない。
    /// <c>false</c> の方言は作れるが、参照される親の行の削除・キーの更新が失敗するので、警告だけを出す。
    /// </para>
    /// </remarks>
    SetNullOnNotNullColumn,

    /// <summary>選んだ項目が、ドットを含む名前の表に触れる（SQLite）</summary>
    /// <remarks>
    /// SQLite は <c>"a"."b"</c> を「添付したデータベース a の表 b」と読むので、a を添付していない限り失敗する
    /// （<see cref="SyncDialectCapabilities.SupportsSchemaQualifiedTableNames"/>）。添付していれば通るので、実行は止めずに
    /// 警告に留める。表ごとに 1 件。
    /// </remarks>
    SchemaQualifiedTableName,

    /// <summary>選んだ列の変更が、既定値のある列の型の種類を変える（SQLite 以外の 4 方言）</summary>
    /// <remarks>
    /// 同期は DB の既定値を保つので、既定値が新しい型に合わないと、同期そのものか既定値を使う行の追加が失敗する
    /// （<see cref="SyncDialectCapabilities.ChecksDefaultOnColumnTypeChange"/>）。合うかは図からは分からないので、
    /// 実行は止めずに警告に留める。
    /// </remarks>
    DefaultOnColumnTypeKindChange,

    /// <summary>
    /// 列が空でないと通らない列の変更（<see cref="SyncDialectCapabilities.RequiresEmptyColumn"/>＝Oracle の型の種類の変更・精度の縮小）より
    /// 前で外し、その後ろで付け直す制約（暗黙に外して付け直す外部キー・一意制約・主キー、主キーの変更の解除、選んだ作り直しの削除）と、
    /// その前で外して付け直さない暗黙の削除（端が消える外部キー・構成列が消える一意制約・主キーが置き換える一意制約）
    /// </summary>
    /// <remarks>
    /// 列に値があると DB がその変更を断り（ORA-01439・ORA-01440・ORA-30082）、DDL が暗黙コミットされるので、先に外した制約は
    /// 付け直されずに残る。値があるかは図からは分からないので、実行は止めずに警告に留める。制約ごとに 1 件。
    /// </remarks>
    ConstraintRebuildAroundEmptyColumnChange,

    /// <summary>
    /// 既存の行（とモデルの外の依存）で断られうる文（主キーの付与・一意制約の追加と作り直し・NOT NULL 化・型の縮小・既定値の無い NOT NULL の
    /// 列の追加・計算列の参照しうる列の変更・使えない日付を確かめ直す表の、型の変更と外部キーの追加と主キーの解除）より前で外し、その文か後ろで
    /// 付け直す制約（暗黙に外して付け直す外部キー・一意制約・主キー、主キーの変更の解除、選んだ作り直しの削除。断られうる文そのものが付け直す
    /// 外部キー・一意制約・主キーを含む）と、その文より前で外して付け直さない暗黙の削除（端が消える外部キー・構成列が消える一意制約・主キーが
    /// 置き換える一意制約）
    /// </summary>
    /// <remarks>
    /// 計画は列の値を見ないので、重複・NULL・長すぎる値・行のある表で DB がその文を断ることを止められない。DDL が暗黙コミットされる方言
    /// （MySQL・Oracle）では、先に外した制約は付け直されずに残る。実行は止めずに警告に留める。制約ごとに 1 件。同じ文が列が空でないと
    /// 通らない変更にも当たるときは <see cref="ConstraintRebuildAroundEmptyColumnChange"/> だけ、長さの上限にも当たるときは
    /// <see cref="ConstraintRebuildAroundLengthLimit"/> だけで名指しする。
    /// </remarks>
    ConstraintRebuildAroundRowDependentChange,

    /// <summary>
    /// 索引のキーか 1 行の長さの上限（<see cref="SyncDialectCapabilities.LengthLimits"/>＝MySQL）を超えうる文（列の型の変更・列の追加・キーの付与）
    /// より前で外し、その文か後ろで付け直す制約と、その文より前で外して付け直さない暗黙の削除
    /// </summary>
    /// <remarks>
    /// 行の値に依らず断られ、利用者が直すのは図の列の長さなので、既存の行で断られうる文
    /// （<see cref="ConstraintRebuildAroundRowDependentChange"/>）と分ける。長さを決められない列と短い文字集合の列では断られないこともあるので、
    /// 実行は止めずに警告に留める。制約ごとに 1 件。
    /// </remarks>
    ConstraintRebuildAroundLengthLimit,

    /// <summary>
    /// 計画が残す外部キーに阻まれて DB が断るかもしれない文（測っていない型の組の列の変更・結びの事実の無いキーの削除・取込が持ち帰らない
    /// 索引が支えうる子の端のキーの削除）のうち先頭へ移さなかったものより前で外し、その文か後ろで付け直す制約と、その文より前で外して
    /// 付け直さない暗黙の削除
    /// </summary>
    /// <remarks>
    /// 断るかもしれない文が 2 つ以上あると、前寄せは 1 つしか先頭へ移せない。先頭の文が DB で通ると、後ろの文が断られたときに、その前で外した
    /// 制約が付け直されずに残る（DDL が暗黙コミットされる方言＝MySQL・Oracle）。断るかは分からないので、実行は止めずに警告に留める。
    /// 制約ごとに 1 件。同じ文が既存の行で断られうる文にも当たるときは <see cref="ConstraintRebuildAroundEmptyColumnChange"/> か
    /// <see cref="ConstraintRebuildAroundRowDependentChange"/> だけで名指しする。
    /// </remarks>
    ConstraintRebuildAroundPresumedRefusal,

    /// <summary>選んだ列の削除で構成列が消える一意制約を、削除を選んでいなくても外した</summary>
    /// <remarks>
    /// 構成列が消える一意制約は同期後に残れない。外さないと、方言によって列の削除が断られるか、一意制約が黙って消える・
    /// 残りの列の制約へ縮む。外したことを名指しするのは、残りの列で作り直すかを利用者が決められるようにするため
    /// （外部キーの消える端は参照する列が消えれば意味を失うので、外すだけで名指ししない）。
    /// </remarks>
    UniqueConstraintDroppedWithColumn,

    /// <summary>選んだ説明の項目が、この方言が保存できない文字を書く（MySQL）</summary>
    /// <remarks>
    /// MySQL は説明の BMP の外の文字（絵文字など）を断らずに 1 文字ずつ <c>?</c> へ置き換えて保存する
    /// （<see cref="QuickER.Dialects.IdentifierLengthLimit.RepresentsSupplementaryCharacters"/>）。差分は置き換えた形で比べるので、
    /// 同期した後に差分は出ないが、DB の説明は図と違う文字になる。表・列ごとに 1 件。
    /// </remarks>
    DescriptionCharactersReplaced,

    /// <summary>
    /// 選んだ主キーの変更の新しい主キーと同じ列集合の一意制約を、削除を選んでいなくても外した（主キーと同じ列集合の一意制約を
    /// 持てない方言＝<see cref="SyncDialectCapabilities.SupportsUniqueConstraintOnPrimaryKey"/> が偽の逐次 DDL の方言＝Oracle）
    /// </summary>
    /// <remarks>
    /// Oracle は同じ列に主キーと一意制約を両方は持てず、主キーの付与が ORA-02261 で断られる。差分は図の主キーと同じ列集合の
    /// 一意制約を比較から外すので、利用者は一意制約の削除を選べない。値の一意性は主キーが保ち、図からの DDL もその一意制約を省くので、
    /// 外して名指しする（付け直さない）。その一意制約を参照する外部キーは外して、新しい主キーへ付け直す。
    /// </remarks>
    UniqueConstraintReplacedByPrimaryKey,

    /// <summary>
    /// 選んだ列の削除で、同期後に残る表の列が 1 本も無くなるので、その表の選んだ列の削除をすべて計画から外した（方言に依らない）
    /// </summary>
    /// <remarks>
    /// 表の列をすべて消す変更は、どの方言でも正しく扱えない（SQL Server・MySQL・Oracle は最後の列の削除を断り、MySQL・Oracle は
    /// それより前の文が暗黙コミットで残る。PostgreSQL は列の無い表を作り、取り込み直すと列を読めない表になる。SQLite は再構築の
    /// 表を作れない）。主キーの解除・一意制約の削除は単独で正しいので残す。表ごとに 1 件。
    /// </remarks>
    TableLeftWithoutColumns,

    /// <summary>
    /// 図の表に列が 1 本も無いので、その表の追加を計画から外した（方言に依らない）
    /// </summary>
    /// <remarks>
    /// 列の無い表は <c>CREATE TABLE t ( );</c> になり、SQL Server・MySQL・Oracle・SQLite は構文エラーで断り、PostgreSQL は
    /// 列の無い表を作るが取り込み直すと列を読めない表になる。図からの DDL は同じ判定（<see cref="SqlTableShape"/>）で図全体を止める。
    /// 表ごとに 1 件。
    /// </remarks>
    TableWithoutColumns,

    /// <summary>
    /// 取込が図へ入れずに捨てた表の中の物（大文字小文字・前後の空白だけ違う列名の後着の列・範囲の外や取り込まなかった表への外部キーなど）が
    /// ある表を作り直す項目を、計画から外した（テーブル再構築の方言＝SQLite）
    /// </summary>
    /// <remarks>
    /// 再構築は live の図から表を作り直すので、捨てた物は新しい表に無く、データごと黙って消える。捨てた物は取込警告が名指しする
    /// （<see cref="SchemaImportWarningKinds.RebuildLosesTableContent"/>）。その表を作り直す選んだ項目（列・制約・列順の変更）と、その表の
    /// 外部キーの端を消す表・列の削除を外す。表ごとに 1 件。
    /// </remarks>
    TableRebuildLosesImportDiscardedContent,

    /// <summary>
    /// 外部キーを支えうるキーを全部外す計画で、後ろで付け直すキー（一意制約の作り直し・主キーの付け替え）が 2 つ以上あるので、
    /// 一意制約の作り直し 1 つを計画から外し、その一意制約を古い形のまま残した（DDL が暗黙コミットされる方言）
    /// </summary>
    /// <remarks>
    /// 支えうるキーの削除の組は最後の 1 文だけが断られ、前の文は通る。付け直すキーが 2 つ以上あると、どう並べても前の方の付け直すキーが
    /// 外れた後に断られ、付け直されずに消える。作り直しを 1 つ外せば、残した一意制約が外部キーを支え続け、ほかの削除は通る。
    /// 外部キーを 1 つのキーに結ぶ方言（<see cref="ForeignKeySupportAfterKeyDrop.BoundKey"/>）で結んだキーが組の中にあるときは、残した一意制約は
    /// 支えにならず、そのキーの削除が次の周で先頭へ移って何も変えずに断られる（文面はこの場合も書く）。外した作り直しごとに 1 件。
    /// </remarks>
    UniqueConstraintRebuildKeptForForeignKey,

    /// <summary>
    /// DB のビューが読む表の列を消す・足す変更と表の削除のうち、ビューを読めなくするものを、計画から外した
    /// （DB のビューを試せる方言＝SQLite。<see cref="SyncPlanContext.LiveDependentCheck"/>）
    /// </summary>
    /// <remarks>
    /// ビューは図に無く、同期はビューを直さないので、読めなくなるビューがあると実行器が同期の前後の比較で見つけて巻き戻す。ビューが読めるかは
    /// 表の列の名前の集合と表の有無だけで決まるので、外すのはその表の列の削除・列の追加・表の削除だけ（型などの変更は流す）。
    /// 計画全体で試して読めなくなるビューがあるときだけ、表ごとに試して原因の表を決める。試せなかった表・ビュー（DB の外の照合順序・
    /// 仮想表のモジュール・関数に頼るもの）は数えない（実行器の比較が最後に拾う）。表ごとに 1 件。
    /// </remarks>
    TableChangeBreaksDependentView,

    /// <summary>
    /// DB のトリガーが参照する表の列を消す・足す変更と表の削除のうち、トリガーを発火できなくするものを、計画から外した
    /// （DB のトリガーを試せる方言＝SQLite。<see cref="SyncPlanContext.LiveDependentCheck"/>）
    /// </summary>
    /// <remarks>
    /// トリガーは図に無く、同期はトリガーを直さない。テーブル再構築はトリガーの本文を検証しないので、トリガーが参照する列・表を消しても
    /// （列の並びを書かない <c>INSERT</c> のトリガーは列を足しても）同期はコミットし、トリガーは発火したときに初めて断られる。外すのは
    /// ビューと同じく、その表の列の削除・列の追加・表の削除だけ（型などの変更は流す）。消した表自身のトリガーは表と一緒に消えるので数えない。
    /// 同じ同期が主キー・一意制約を変えてトリガーの <c>ON CONFLICT</c> の的が消える形は計画では試さない（実行器の同期の前後の比較が
    /// 巻き戻して名指しする）。表ごとに 1 件。
    /// </remarks>
    TableChangeBreaksDependentTrigger,

    /// <summary>
    /// 作り直す表の DB の索引（図に無い）が読む列の削除を、計画から外した（作り直しの途中で索引を作れず、同期全体が巻き戻るため。
    /// DB の索引を試せる方言＝SQLite。<see cref="SyncPlanContext.LiveDependentCheck"/>）
    /// </summary>
    /// <remarks>
    /// 再構築は索引を原文で作り直すので、索引が読む列（列の並び・式・部分索引の <c>WHERE</c>）を消すと <c>no such column</c> で断られる。
    /// 外すのはその表の列の削除だけで、列の追加・型の変更などは流す。消した表の索引は表と一緒に消えるので数えない。同期の前に判定の写しで
    /// 作れない索引（DB の外で登録した照合順序・アプリの関数を使うもの）は数えない。表ごとに 1 件。
    /// </remarks>
    TableChangeBreaksDependentIndex,

    /// <summary>
    /// DB のビュー・トリガー（図に無い）が表の列を位置で読み書きするのに、同期がその表の残る列の位置を動かすので、その表の列の削除・
    /// 列の追加・列順の変更を計画から外した（DB のビュー・トリガーを試せる方言＝SQLite。<see cref="SyncPlanContext.LiveDependentCheck"/>）
    /// </summary>
    /// <remarks>
    /// 列の並びを書いた <c>SELECT *</c> のビュー・列の並びの無い <c>INSERT</c>・<c>INSERT … SELECT *</c> は列を位置で対応付けるので、
    /// 列の数を変えずに残る列の位置を動かす変更（並べ替え・真ん中の列の名前の変更）の後も読める・発火できるまま別の列を指す（エラーに
    /// ならず、実行器の前後の比較も拾わない）。末尾の列の名前の変更と末尾への列の追加は位置を動かさないので外さない。列の番号で並べる
    /// <c>ORDER BY 2</c> のような名前で読むビューは判定しない（docs の既知の割り切り）。表ごとに 1 件。
    /// </remarks>
    TableChangeShiftsPositionalDependent,

    /// <summary>
    /// DB の外（アプリ）で登録した照合順序・関数を使う物（索引・制約・仮想の生成列）があり、QuickER の接続では作り直せない表を作り直す項目を、
    /// 計画から外した（テーブル再構築の方言＝SQLite。<see cref="SyncPlanContext.RebuildBlockers"/>）
    /// </summary>
    /// <remarks>
    /// 再構築は索引を原文で作り直し、写すときに列を読むので、照合順序・関数の無い QuickER の接続では索引を作れず、仮想の生成列を読めず、
    /// 同期全体が巻き戻る。照合順序を使う索引と、主キー・一意制約の列に直に書いた照合順序は、作り直しの RENAME がスキーマ全体を
    /// 読み直すときにも断られるので、ほかの表の作り直しも止める（大域）。外すのは取込が捨てた物の除外と同じ項目（その表を作り直す項目と、その表の外部キーの端を消す削除）で、列の追加と
    /// 表の削除は流す。表ごとに 1 件。
    /// </remarks>
    TableRebuildBlockedByExternalDefinition,

    /// <summary>
    /// 選んだ主キーの変更が、DB が主キーへ入れられない計算列（生成列）を新しい主キーへ入れるので、その主キーの変更を計画から外した
    /// （<see cref="SyncDialectCapabilities.ComputedColumnInPrimaryKey"/> が受けない方言＝SQL Server の NULL 許容の計算列・MySQL の計算列）
    /// </summary>
    /// <remarks>
    /// SQL Server は NULL 許容の計算列を主キーにできず（8111）、計算列を ALTER COLUMN で NOT NULL にもできない（4928）。MySQL は仮想の生成列を
    /// 主キーにできない（3106）。図は計算列の式も永続か仮想かも持たないので、MySQL では永続の生成列（DB は受ける）を含む変更も外す。
    /// 主キーの変更を外すので、その新しい主キーを前提にする項目も外れる。主キーの変更ごとに 1 件。
    /// </remarks>
    PrimaryKeyOnComputedColumn,

    /// <summary>
    /// 選んだ列の追加の型を、足す先の DB の表が断るので、その列の追加を計画から外した（<see cref="SyncPlanContext.ColumnTypeRestrictions"/>＝
    /// SQLite の STRICT の表）
    /// </summary>
    /// <remarks>
    /// STRICT の表は、決まった型の名前（INT・INTEGER・REAL・TEXT・BLOB・ANY）のほかの型の列を <c>ALTER TABLE … ADD COLUMN</c> で足す文を
    /// 断り、同期全体が巻き戻る。作り直す表（作り直しは STRICT を落とす）の列の追加は外さない。列の追加ごとに 1 件。
    /// </remarks>
    AddColumnTypeRefusedByTable,

    /// <summary>
    /// 選んだ列の変更・列の説明・列順の変更が、DB のカタログが正しく返さない列の定義を書き直して壊すので、その項目を計画から外した
    /// （<see cref="SyncPlanContext.ColumnRewriteCheck"/>＝MySQL）
    /// </summary>
    /// <remarks>
    /// MySQL の列の変更は定義の全部を書き直す。enum・set の選択肢の中の基本多言語面の外の文字（絵文字など）はカタログが <c>?</c> で返すので、
    /// 書き直すと選択肢が <c>?</c> に変わる。図に本当の選択肢を書いた型の変更は外さない。壊れる列ごとに 1 件。
    /// </remarks>
    ColumnDefinitionUnreadable,

    /// <summary>
    /// 選んだ制約を作る項目（表の追加・主キーの変更・一意制約と外部キーの追加と作り直し）の制約名が、同じ計画が作るほかの制約の名前と
    /// 方言の名前の範囲（<see cref="SyncDialectCapabilities.ConstraintNamesCollide"/>）で重なるので、その項目を計画から外した。
    /// 図の表か制約の名前を変えるまで、両方は作れない
    /// </summary>
    /// <remarks>
    /// 2 つ目の制約を作る文は名前の重複で断られ、暗黙コミットの方言では前の文が適用されたまま残る。残すのは、制約を作る文が先に流れるほう
    /// （同じ種類の文では表の名前の順で先のほう）で、選んだ順と図の並びには依らない。既定の主キー名は <c>PK_</c> に安全化した表名を付けたもので、
    /// <c>a b</c> と <c>a_b</c> のように違う表で同じになる。1 つの表の追加の中で名前が重なるときは、その表の追加を外す（Detail の表は外した表自身）。
    /// 外した項目を前提にする項目も外れる。外した項目ごとに 1 件（主キーを既定名で付け直させる主キーの列の変更は、同じ表の分を 1 件にまとめる）。
    /// </remarks>
    ConstraintNameCollision,

    /// <summary>
    /// 選んだ制約を作る項目（表の追加・主キーの変更・一意制約と外部キーの追加と作り直し）の制約名が、DB にある制約の名前と方言の名前の範囲
    /// （<see cref="SyncDialectCapabilities.ConstraintNamesCollide"/>）で重なるので、その項目を計画から外した。
    /// 図の表か制約の名前、または DB の制約の名前を変えるまで足せない
    /// </summary>
    /// <remarks>
    /// 相手は、図に入らない制約（主キー・取込が図へ入れなかった外部キー・無効化された制約＝
    /// <see cref="SyncPlanContext.UnmodeledConstraintNames"/>）と、既定の主キー名に対しては同期の後も残る一意制約・外部キー。
    /// 足す一意制約・外部キーが、同期の後も残る一意制約・外部キーと重なるときは
    /// <see cref="SelectedItemRequiresUnselectedItem"/> で名指しする。外した項目を前提にする項目も外れる。外した項目ごとに 1 件
    /// （主キーを既定名で付け直させる主キーの列の変更は、同じ表の分を 1 件にまとめる）。
    /// </remarks>
    ConstraintNameHeldInDatabase,

    /// <summary>
    /// 選んだ表の追加の制約名が、この同期が外す DB の主キーの名前だけと重なるので、その表の追加を計画から外した
    /// </summary>
    /// <remarks>
    /// 表の追加は主キーを外す文より前に流れるので、同じ同期では名前がまだ空いていない。反映の後にもう一度比べると、名前が空いていれば
    /// 足せる（Oracle では主キーの索引が同じ名前で残ることがある）。相手の主キーを外す変更が最後の計画に残るときだけ、この種類で名指しする
    /// （ほかの理由で外れたら <see cref="ConstraintNameHeldInDatabase"/>）。外した項目ごとに 1 件。
    /// </remarks>
    ConstraintNameFreedByThisSync,

    /// <summary>
    /// 選んだ外部キーの追加・作り直しの定義（子の表・親の表・列の組の集合）が、同じ計画が作るほかの外部キーと同じで、方言が同じ定義の外部キーを
    /// 2 本持てない（<see cref="SyncDialectCapabilities.AllowsDuplicateForeignKeyDefinitions"/>＝Oracle）ので、その項目を計画から外した
    /// </summary>
    /// <remarks>
    /// 2 本目を付ける文は断られ（ORA-02275）、暗黙コミットの方言では前の文が適用されたまま残る。残すのは作り直しのほう、どちらも同じ種類なら
    /// 制約名の順で先のほう。DB に残る外部キーと同じ定義のときは <see cref="SelectedItemRequiresUnselectedItem"/> で名指しする。外した項目
    /// ごとに 1 件。
    /// </remarks>
    DuplicateForeignKeyDefinition,

    /// <summary>
    /// 選んだ外部キーの参照先の親のキーが、DB の外で登録した照合順序か列の既定と違う照合順序を使い、同期の後の外部キーの検査が断られるので、その外部キーの追加・作り直し
    /// （子の表がこの同期で足す表なら表の追加）を計画から外した（<see cref="SyncPlanContext.UncheckableParentKeys"/>＝SQLite）
    /// </summary>
    /// <remarks>
    /// 子の表の <c>PRAGMA foreign_key_check</c> が <c>no such collation sequence</c> か <c>foreign key mismatch</c> で断られ、
    /// 同期全体が巻き戻る。DB の側でキーの照合順序を列の既定にそろえ、列の既定も組み込みのものにしてから取り込み直す。外部キーごとに 1 件。
    /// </remarks>
    ForeignKeyToUncheckableParentKey,

    /// <summary>
    /// 同じ定義（子の表・親の表・列の組）の外部キーを外す変更と作る変更（外部キーの名前の変更など）を両方選んだが、片方が別の理由で計画から外れたので、
    /// もう片方も計画から外した
    /// </summary>
    /// <remarks>
    /// 片方だけを流すと、DB から外部キーが消えるか、同じ定義の外部キーが 2 本になる。片方が外れた理由は別の警告が名指しする。組ごとに 1 件。
    /// </remarks>
    ForeignKeyReplacementWithdrawn,

    /// <summary>
    /// 同じ列の集合のキー（一意制約か主キー）を外す変更と作る変更（一意制約の名前の変更・主キーと一意制約の列の入れ替えなど）を両方選んだが、
    /// 作る変更が別の理由で計画から外れたので、外す変更も計画から外した
    /// </summary>
    /// <remarks>
    /// 外す変更だけを流すと、列の値の一意性が DB から消える。同期の後に同じ列の集合の一意制約か主キーが残るなら外さない。
    /// 作る変更が外れた理由は別の警告が名指しする。残すキーごとに 1 件。
    /// </remarks>
    KeyRemovalWithdrawn,

    /// <summary>
    /// 選んだ項目を、図に入らない DB の制約（無効化された制約と、ほかのスキーマ・ほかのデータベースの表の外部キー）のために DB が断るので、
    /// その項目を計画から外した（<see cref="SyncPlanContext.UnmodeledConstraints"/>＝Oracle・MySQL）
    /// </summary>
    /// <remarks>
    /// 流すと、暗黙コミットの方言では、断られる前に外した外部キーが消えたまま残る。その制約を DB で削除すれば反映できる。外部キーの子の表を
    /// この同期で消すときは、次の同期で反映できる。外した項目ごとに 1 件。
    /// </remarks>
    BlockedByUnmodeledConstraint,

    /// <summary>
    /// 選んだ列の追加・変更か、その列を持つ表の追加を、図の列に型が無いので計画から外した（列の宣言に型を要する方言
    /// ＝<see cref="SyncDialectCapabilities.AllowsColumnWithoutType"/> が偽）
    /// </summary>
    /// <remarks>型の無い列の文は構文エラーで断られ、暗黙コミットの方言では前の文が適用されたまま残る。列ごとに 1 件。</remarks>
    ColumnWithoutType,

    /// <summary>
    /// 選んだ NOT NULL の列の追加を、DB がエラーを出さずに、既存の行を使えない日時（<c>0000-00-00 00:00:00</c>）で埋めうる
    /// （<see cref="AddedNotNullColumnFill.UnusableDate"/>＝MySQL の <c>timestamp</c>）
    /// </summary>
    /// <remarks>列の追加は計画に残す。サーバーの設定によっては現在の日時で埋まる。列ごとに 1 件。</remarks>
    AddedTimestampMayFillZeroDate,
}

/// <summary>
/// 実行計画に付随する警告 1 件（言語中立）
/// </summary>
/// <param name="Kind">警告種別</param>
/// <param name="TableName">
/// 対象テーブル。<see cref="SyncPlanWarningKind.ForeignKeyRebuildMayLoseCandidateKey"/> では
/// 外部キーを保有する子テーブル、<see cref="SyncPlanWarningKind.UniqueConstraintDropMayBreakForeignKey"/>
/// では一意制約を削除するテーブル（＝外部キーの参照先）、<see cref="SyncPlanWarningKind.ForeignKeyColumnTypeMismatch"/>
/// では外部キーを保有する子テーブル、<see cref="SyncPlanWarningKind.SelectedItemRequiresUnselectedItem"/> では
/// 計画から外した項目のテーブル、<see cref="SyncPlanWarningKind.ForeignKeyNotOnCandidateKey"/> と
/// <see cref="SyncPlanWarningKind.SetDefaultOnNotNullColumn"/> と <see cref="SyncPlanWarningKind.SetNullOnNotNullColumn"/> では外部キーを保有する子テーブル、<see cref="SyncPlanWarningKind.SchemaQualifiedTableName"/> ではドットを含む表名（Detail は空）、
/// <see cref="SyncPlanWarningKind.DefaultOnColumnTypeKindChange"/> では列のテーブル（Detail は「列名 (旧の型 → 新しい型)」）、
/// <see cref="SyncPlanWarningKind.ConstraintRebuildAroundEmptyColumnChange"/> では制約を持つテーブル（外部キーは子テーブル。Detail は
/// 「制約名 (表.列: 旧の型 → 新しい型, …)」で、主キーの制約名は <c>PRIMARY KEY</c>）、
/// <see cref="SyncPlanWarningKind.ConstraintRebuildAroundRowDependentChange"/> と
/// <see cref="SyncPlanWarningKind.ConstraintRebuildAroundLengthLimit"/> では制約を持つテーブル（外部キーは子テーブル。Detail は
/// 「制約名 (断られうる文, …)」で、文は <c>表.列: NOT NULL</c>・<c>表.列: 旧の型 → 新しい型</c>・<c>表.列: ADD NOT NULL</c>・
/// <c>表.列: ADD 型</c>・<c>表.列: DROP</c>・<c>PRIMARY KEY 表 (列, …)</c>・<c>PRIMARY KEY 表: DROP</c>・<c>UNIQUE 表 (列, …)</c>・
/// <c>FOREIGN KEY 子 (列, …) REFERENCES 親 (列, …)</c>、主キーの制約名は <c>PRIMARY KEY</c>）、
/// <see cref="SyncPlanWarningKind.ConstraintRebuildAroundPresumedRefusal"/> では制約を持つテーブル（外部キーは子テーブル。Detail は
/// 「制約名 (断るかもしれない文, …)」で、文は <c>表.列: 旧の型 → 新しい型</c>・<c>PRIMARY KEY 表: DROP</c>・<c>UNIQUE 表 (列, …): DROP</c>、
/// 主キーの制約名は <c>PRIMARY KEY</c>）、
/// <see cref="SyncPlanWarningKind.UniqueConstraintDroppedWithColumn"/> と <see cref="SyncPlanWarningKind.UniqueConstraintReplacedByPrimaryKey"/> では一意制約のテーブル（Detail は「制約名 (構成列, …)」）、
/// <see cref="SyncPlanWarningKind.DescriptionCharactersReplaced"/> では説明のテーブル（Detail は「表」または「表.列」）、
/// <see cref="SyncPlanWarningKind.TableLeftWithoutColumns"/> では列を消す表（Detail は計画から外した列の削除の列名をカンマ区切りで並べたもの）、
/// <see cref="SyncPlanWarningKind.TableWithoutColumns"/> では追加を外した列の無い表（Detail は空）、
/// <see cref="SyncPlanWarningKind.TableRebuildDropsColumnAttribute"/> では作り直す表（Detail は作り直しで失われる属性をカンマ区切りで並べたもの）、
/// <see cref="SyncPlanWarningKind.TableRebuildLosesImportDiscardedContent"/> では作り直しを外した表（Detail は取込警告が名指しした捨てた物をカンマ区切りで並べたもの）、
/// <see cref="SyncPlanWarningKind.UniqueConstraintRebuildKeptForForeignKey"/> では一意制約の表（Detail は「残した一意制約の名前 (支える外部キーの名前)」）、
/// <see cref="SyncPlanWarningKind.TableChangeBreaksDependentView"/> では変更を外した表（Detail は読めなくなるビューの名前をカンマ区切りで並べたもの）、
/// <see cref="SyncPlanWarningKind.TableChangeBreaksDependentTrigger"/> では変更を外した表（Detail は発火できなくなるトリガーの名前をカンマ区切りで並べたもの）、
/// <see cref="SyncPlanWarningKind.TableChangeBreaksDependentIndex"/> では列の削除を外した表（Detail は作り直せなくなる索引の名前をカンマ区切りで並べたもの）、
/// <see cref="SyncPlanWarningKind.TableChangeShiftsPositionalDependent"/> では変更を外した表（Detail は位置で読み書きするビュー・トリガーの名前を
/// ビュー → トリガーの順にカンマ区切りで並べたもの）、
/// <see cref="SyncPlanWarningKind.TableRebuildBlockedByExternalDefinition"/> では作り直しを外した表（Detail は作り直しを止める物の名指し
/// ＝<see cref="TableRebuildBlocker.Detail"/> をカンマ区切りで並べたもの）、
/// <see cref="SyncPlanWarningKind.PrimaryKeyOnComputedColumn"/> では主キーの変更を外した表（Detail は DB が主キーへ入れられない計算列の名前を
/// カンマ区切りで並べたもの）、
/// <see cref="SyncPlanWarningKind.AddColumnTypeRefusedByTable"/> では列の追加を外した表（Detail は「列名 (表が断る型)」）、
/// <see cref="SyncPlanWarningKind.ColumnDefinitionUnreadable"/> では列の変更・説明・列順を外した表（Detail は「列名 (カタログが返した定義)」）、
/// <see cref="SyncPlanWarningKind.ConstraintNameCollision"/> では制約を作る項目を外した表（Detail は「重なる制約名 (その名前の制約を作る表)」）、
/// <see cref="SyncPlanWarningKind.ConstraintNameHeldInDatabase"/> と <see cref="SyncPlanWarningKind.ConstraintNameFreedByThisSync"/> では
/// 制約を作る項目を外した表（Detail は「重なる制約名 (DB でその名前の制約を持つ表)」）、
/// <see cref="SyncPlanWarningKind.DuplicateForeignKeyDefinition"/> では外部キーを保有する子テーブル（Detail は「外した外部キーの名前
/// (計画に残る同じ定義の外部キーの名前)」）、
/// <see cref="SyncPlanWarningKind.ForeignKeyToUncheckableParentKey"/> では外部キーを保有する子テーブル（Detail は「外部キーの名前 (親の表: 親のキーの名指し)」
/// ＝名指しは <see cref="UncheckableParentKey.Detail"/>）、
/// <see cref="SyncPlanWarningKind.ForeignKeyReplacementWithdrawn"/> では外部キーを保有する子テーブル（Detail は「外す外部キーの名前 → 作る外部キーの名前」。
/// 同じ名前なら名前だけ）、
/// <see cref="SyncPlanWarningKind.KeyRemovalWithdrawn"/> では一意制約か主キーを持つ表（Detail は「外さない一意制約の名前 (構成列, …)」か
/// 「PRIMARY KEY (主キーの列, …)」）、
/// <see cref="SyncPlanWarningKind.BlockedByUnmodeledConstraint"/> では外した項目の表（Detail は「外した対象 (断らせる制約, …)」。対象は制約名・列名・
/// <c>PRIMARY KEY</c> か表の削除の <c>TABLE</c>、制約は <see cref="UnmodeledConstraint.DisplayName"/>）、
/// <see cref="SyncPlanWarningKind.ColumnWithoutType"/> と <see cref="SyncPlanWarningKind.AddedTimestampMayFillZeroDate"/> では列の表（Detail は列名）
/// </param>
/// <param name="Detail">
/// 補足（外部キー制約名など。無ければ空文字）。
/// <see cref="SyncPlanWarningKind.UniqueConstraintDropMayBreakForeignKey"/> では「子の表.壊れうる外部キーの制約名」。
/// <see cref="SyncPlanWarningKind.ForeignKeyColumnTypeMismatch"/> では外し直さない外部キー、または計画から外した追加・作り直しの外部キーの制約名。
/// <see cref="SyncPlanWarningKind.TableRebuildDropsColumnAttribute"/> では失われる属性の SQL キーワードを
/// カンマ区切りで並べたもの（<c>AUTOINCREMENT, DEFAULT</c> 等）。SQL の綴りそのものなので言語中立に扱える。
/// <see cref="SyncPlanWarningKind.SelectedItemRequiresUnselectedItem"/> では「外した項目の対象 (足りないもの)」
/// （例 <c>FK_orders_customer (customer)</c>・<c>PRIMARY KEY (orders.code)</c>・<c>code (PRIMARY KEY)</c>）。
/// <see cref="SyncPlanWarningKind.ForeignKeyNotOnCandidateKey"/> では外部キーの制約名。
/// <see cref="SyncPlanWarningKind.SetDefaultOnNotNullColumn"/> では「外部キーの制約名 (NOT NULL の子の列, …)」。
/// <see cref="SyncPlanWarningKind.SetNullOnNotNullColumn"/> では「外部キーの制約名 (同期後に NOT NULL の子の列, …)」。
/// 対象は制約名・列名か <c>PRIMARY KEY</c>、足りないものは表名・<c>表.列</c>か <c>PRIMARY KEY</c>（識別子と SQL の綴り）
/// </param>
public sealed record SyncPlanWarning(
    SyncPlanWarningKind Kind,
    string TableName,
    string Detail = ""
);

/// <summary>
/// 差分項目から組み立てた方言中立の実行計画（DB へ流す文の並び）
/// </summary>
/// <remarks>
/// <para>
/// <see cref="SyncPlanner.BuildPlan"/> が選択済み項目から作る。方言別レンダラーは文の並び（<see cref="Steps"/>）を
/// <see cref="StepSections"/> でセクションへまとめ、文の型ごとに SQL へ変換するだけでよい。
/// </para>
/// <para>
/// <see cref="Rebuilds"/>・<see cref="Reorders"/> は文の並びから導く読み取り専用の形で、初めて読まれたときに導いて覚える。
/// </para>
/// </remarks>
public sealed class SyncPlan
{
    private IReadOnlyList<TableRebuildPlan>? rebuilds;
    private IReadOnlyList<TableReorderPlan>? reorders;

    /// <summary>
    /// 文の並び（実行順）。先頭の <see cref="MovedFirstCount"/> 個が前寄せした文で、その後ろに、種類の固定の順に並べた文、列を動かす文、
    /// 表を作り直す文が続く
    /// </summary>
    public IReadOnlyList<SyncStep> Steps { get; init; } = [];

    /// <summary>
    /// 必ず断られる文として計画の先頭へ移した文の数（DDL が暗黙コミットされる方言の前寄せ＝<see cref="Sync.Assessment.MoveFirst"/>。
    /// 無ければ 0）
    /// </summary>
    internal int MovedFirstCount { get; init; }

    /// <summary>
    /// 逐次 DDL で表現できない変更をテーブル再構築でまとめた計画（表を作り直す文の中身を文の順に。rebuild 方言のみ・他方言は空）
    /// </summary>
    public IReadOnlyList<TableRebuildPlan> Rebuilds =>
        rebuilds ??= [.. Steps.OfType<RebuildTableStep>().Select(step => step.Rebuild)];

    /// <summary>
    /// 列順をネイティブ DDL（<c>ALTER TABLE ... MODIFY ... AFTER</c>）で並べ替える計画（列を動かす文を表ごとにまとめたもの。
    /// Native 方言＝MySQL のみ・他方言は空。rebuild 方言では再構築へ畳むためここは常に空）
    /// </summary>
    public IReadOnlyList<TableReorderPlan> Reorders => reorders ??= BuildReorders(Steps);

    /// <summary>
    /// この計画を実行する前に利用者へ伝えるべき警告（言語中立・SQL 生成には影響しない）
    /// </summary>
    /// <remarks>
    /// 警告があっても計画自体は実行可能な形で成立している（危険な部分は除外済み、または実行時に失敗しうると
    /// 分かっているだけ）。表示層は実行確認の文言へ織り込む。
    /// </remarks>
    public IReadOnlyList<SyncPlanWarning> Warnings { get; init; } = [];

    /// <summary>
    /// 利用者が選んだのに、計画が外した項目（選んだ元の項目そのもの）。外した理由はそれぞれ警告（<see cref="Warnings"/>）で名指しする
    /// </summary>
    /// <remarks>
    /// 外す理由は、外した項目を名指しする警告の種別のとおり。
    /// <list type="bullet">
    /// <item>選んでいない変更を前提にする項目と、同期後も残る DB の制約と名前・定義・列集合が重なる追加
    /// （<see cref="SyncPlanWarningKind.SelectedItemRequiresUnselectedItem"/>）。</item>
    /// <item>同期後に両端の型が食い違う外部キーの追加と作り直し（<see cref="SyncPlanWarningKind.ForeignKeyColumnTypeMismatch"/>）。</item>
    /// <item>作れない方言の、子の列が NOT NULL になる SET NULL の外部キーの追加と作り直し
    /// （<see cref="SyncPlanWarningKind.SetNullOnNotNullColumn"/>）。</item>
    /// <item>列の無い表の追加（<see cref="SyncPlanWarningKind.TableWithoutColumns"/>）と、表の列が 1 本も残らなくなる列の削除
    /// （<see cref="SyncPlanWarningKind.TableLeftWithoutColumns"/>）。</item>
    /// <item>取込が捨てた物のある表・DB の外の物で作り直せない表を作り直す項目
    /// （<see cref="SyncPlanWarningKind.TableRebuildLosesImportDiscardedContent"/>・
    /// <see cref="SyncPlanWarningKind.TableRebuildBlockedByExternalDefinition"/>）。</item>
    /// <item>DB のビュー・トリガー・索引を壊す変更（<see cref="SyncPlanWarningKind.TableChangeBreaksDependentView"/>・
    /// <see cref="SyncPlanWarningKind.TableChangeBreaksDependentTrigger"/>・
    /// <see cref="SyncPlanWarningKind.TableChangeBreaksDependentIndex"/>）と、DB のビュー・トリガーが位置で読み書きする表の列の位置を動かす変更
    /// （<see cref="SyncPlanWarningKind.TableChangeShiftsPositionalDependent"/>）。</item>
    /// <item>外部キーを支え続けるために残した一意制約の作り直し
    /// （<see cref="SyncPlanWarningKind.UniqueConstraintRebuildKeptForForeignKey"/>）。</item>
    /// <item>DB が主キーへ入れられない計算列を新しい主キーへ入れる主キーの変更
    /// （<see cref="SyncPlanWarningKind.PrimaryKeyOnComputedColumn"/>）。</item>
    /// <item>作り直さない表へ、その表が断る型の列を足す項目（<see cref="SyncPlanWarningKind.AddColumnTypeRefusedByTable"/>）。</item>
    /// <item>カタログが正しく返さない列の定義を書き直して壊す列の変更・説明・列順（<see cref="SyncPlanWarningKind.ColumnDefinitionUnreadable"/>）。</item>
    /// <item>計画のほかの項目が作る制約（か、項目自身のほかの制約）と名前が重なる制約を作る項目（<see cref="SyncPlanWarningKind.ConstraintNameCollision"/>）。</item>
    /// <item>DB にある制約と名前が重なる制約を作る項目（<see cref="SyncPlanWarningKind.ConstraintNameHeldInDatabase"/>・
    /// <see cref="SyncPlanWarningKind.ConstraintNameFreedByThisSync"/>）。</item>
    /// <item>計画のほかの外部キーと定義が同じ外部キーの追加・作り直し
    /// （<see cref="SyncPlanWarningKind.DuplicateForeignKeyDefinition"/>）。</item>
    /// <item>検査に使えない照合順序の親のキーへの外部キーの追加・作り直しと、そうした外部キーを持つ表の追加
    /// （<see cref="SyncPlanWarningKind.ForeignKeyToUncheckableParentKey"/>）。</item>
    /// <item>同じ定義の外部キーを外す項目と作る項目の、もう片方が外れた項目
    /// （<see cref="SyncPlanWarningKind.ForeignKeyReplacementWithdrawn"/>）。</item>
    /// <item>同じ列の集合のキーを作る項目が外れ、流すと列の値の一意性が消える、一意制約の削除・作り直しと主キーの変更
    /// （<see cref="SyncPlanWarningKind.KeyRemovalWithdrawn"/>）。</item>
    /// <item>図に入らない DB の制約に断られる項目（<see cref="SyncPlanWarningKind.BlockedByUnmodeledConstraint"/>）。</item>
    /// <item>図で型の無い列の追加・変更と、その列を持つ表の追加（<see cref="SyncPlanWarningKind.ColumnWithoutType"/>）。</item>
    /// </list>
    /// 型の変更も含む列の変更で NULL 許容化だけを外した項目もここに入る（型の変更は計画に残る）。警告と一覧は同じ箇所で必ず一緒に積む。
    /// </remarks>
    public IReadOnlyList<SchemaDiffItem> ExcludedItems { get; init; } = [];

    /// <summary>流す文が 1 つも無いか</summary>
    public bool IsEmpty => Steps.Count == 0;

    /// <summary>計画の列を動かす文を、表ごとの並べ替えの計画へまとめる</summary>
    /// <param name="steps">計画の文の並び</param>
    /// <returns>
    /// 並べ替えの計画（隣り合う、同じ表・同じ元の項目の列を動かす文を 1 つにまとめる。元の項目は選んだ項目から来た文のときだけ持つ）
    /// </returns>
    private static IReadOnlyList<TableReorderPlan> BuildReorders(IReadOnlyList<SyncStep> steps)
    {
        var reorders = new List<ReorderGroup>();

        foreach (var move in steps.OfType<MoveColumnStep>())
        {
            var source = (move.Origin as SelectedOrigin)?.Item;

            if (
                reorders.Count == 0
                || !SchemaNames.AreSame(reorders[^1].TableName, move.TableName)
                || !ReferenceEquals(reorders[^1].Source, source)
            )
            {
                reorders.Add(new ReorderGroup(move.TableName, source));
            }

            reorders[^1].Moves.Add(new ColumnMove(move.Column, move.AfterColumn));
        }

        return
        [
            .. reorders.Select(group => new TableReorderPlan
            {
                TableName = group.TableName,
                Moves = group.Moves,
                SourceItems = group.Source is null ? [] : [group.Source],
            }),
        ];
    }

    /// <summary>1 つの並べ替えの計画になる、隣り合う列を動かす文のまとまり</summary>
    private sealed record ReorderGroup(string TableName, SchemaDiffItem? Source)
    {
        public List<ColumnMove> Moves { get; } = [];
    }
}

/// <summary>
/// テーブル再構築（新テーブル作成 → データ移送 → 入替）1 件分の実行計画
/// </summary>
/// <remarks>
/// <para>
/// SQLite は <c>ALTER COLUMN</c> / <c>ADD・DROP CONSTRAINT</c> を持たないため、列型変更・列削除・FK 変更は
/// テーブル再構築で実現する。再構築後のスキーマ（<see cref="NewDefinition"/>）は「DB 現状（live）＋選択された差分のみ」
/// を合成したもので、未選択の変更は決して混入させない（<see cref="SyncPlanner"/> が合成する）。
/// </para>
/// <para>
/// <see cref="CreateOnly"/> が <c>true</c> のときは新規テーブル作成のみで、データ移送・旧テーブルの
/// DROP / RENAME を行わない（<see cref="CopyColumns"/> / <see cref="AuxiliaryObjects"/> は空）。
/// </para>
/// </remarks>
public sealed class TableRebuildPlan
{
    /// <summary>再構築対象のテーブル名</summary>
    public string TableName { get; init; } = string.Empty;

    /// <summary>再構築後のテーブル定義（合成済み・深いコピー）</summary>
    public Entity NewDefinition { get; init; } = new();

    /// <summary>再構築後に張る外部キー仕様（解決済み・<c>CREATE TABLE</c> 内へインライン出力する）</summary>
    public IReadOnlyList<TableRebuildForeignKey> ForeignKeys { get; init; } = [];

    /// <summary>新規テーブル作成のみか（データ移送・DROP / RENAME を行わない）</summary>
    public bool CreateOnly { get; init; }

    /// <summary>
    /// データ移送（<c>INSERT ... SELECT</c>）の対象列名（live と <see cref="NewDefinition"/> の両方に存在する列）
    /// </summary>
    /// <remarks>
    /// 空でも（元の列をすべて消して新しい列を足す）再構築は行の数を保つ（新しい列は NULL。NOT NULL の新しい列があれば
    /// DB が断って巻き戻る）。
    /// </remarks>
    public IReadOnlyList<string> CopyColumns { get; init; } = [];

    /// <summary>
    /// 移送の前に NULL を断る写す列（再構築の後に rowid の別名＝NULL を採番の値へ置き換える主キーになり、live では別名でなかった列。
    /// 無ければ null）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 別名の列は NOT NULL を宣言しても NULL を断らないので、そのまま写すと NULL が黙って採番の値に変わる。同期スクリプトは移送の前に
    /// この列の NULL を断り、ほかの方言の NOT NULL 化と同じく失敗して巻き戻る（計画は列の値を見ないので、値の検査はスクリプトの文が
    /// 行う）。
    /// </para>
    /// <para>
    /// live で既に別名の列は NULL を持てないので印さない（SQLite から取り込んだ INTEGER の主キーの表の再構築のスクリプトは変わらない）。
    /// 別名になるのは単一列の主キーだけなので、1 つの再構築に多くても 1 列。判定は
    /// <see cref="SyncDialectCapabilities.SingleColumnPrimaryKeyReplacesNull"/>。
    /// </para>
    /// </remarks>
    public string? RowidAliasNullGuardColumn { get; init; }

    /// <summary>再構築後に再現する補助オブジェクト（インデックス・トリガー）</summary>
    /// <remarks>
    /// 一意制約は意味モデル（<see cref="Entity.UniqueConstraints"/>）が正本のため、
    /// <see cref="NewDefinition"/> 側で合成済み＝ここには含まれない。
    /// </remarks>
    public IReadOnlyList<SchemaAuxiliaryObject> AuxiliaryObjects { get; init; } = [];

    /// <summary>この再構築の由来となった差分項目（UI の確認表示用）</summary>
    public IReadOnlyList<SchemaDiffItem> SourceItems { get; init; } = [];
}

/// <summary>
/// ネイティブ列順変更（<c>ALTER TABLE ... MODIFY ... AFTER</c>）1 テーブル分の実行計画
/// </summary>
/// <remarks>
/// 逐次 DDL で列を並べ替えられる方言（MySQL）向け。<see cref="Moves"/> は「最小移動」に刈り込まれており
/// （最長増加部分列を不動とし、それ以外の列だけを移動する）、各移動は目標順で前から確定する
/// （<see cref="SyncPlanner"/> が合成する）。
/// </remarks>
public sealed class TableReorderPlan
{
    /// <summary>並べ替え対象のテーブル名</summary>
    public string TableName { get; init; } = string.Empty;

    /// <summary>実行順に並んだ列移動一覧（各列を <see cref="ColumnMove.AfterColumn"/> の直後へ動かす）</summary>
    public IReadOnlyList<ColumnMove> Moves { get; init; } = [];

    /// <summary>この並べ替えの由来となった差分項目（UI の確認表示用）</summary>
    public IReadOnlyList<SchemaDiffItem> SourceItems { get; init; } = [];
}

/// <summary>
/// ネイティブ列順変更での 1 列分の移動
/// </summary>
/// <param name="Column">
/// 移動する列の完全定義（合成済み）。選択済み AlterColumn / AddColumn があればその新定義、無ければ live 定義
/// </param>
/// <param name="AfterColumn">
/// この列を直後へ置く列名。<c>null</c> のときは先頭（<c>FIRST</c>）へ移動する
/// </param>
public sealed record ColumnMove(Column Column, string? AfterColumn);

/// <summary>
/// テーブル再構築の <c>CREATE TABLE</c> にインライン出力する、解決済みの外部キー 1 件
/// </summary>
/// <param name="ConstraintName">FK 制約名</param>
/// <param name="ChildColumns">子テーブル側の外部キー列名（宣言順。複合外部キーは 2 件以上）</param>
/// <param name="ParentTable">参照先（親）テーブル名</param>
/// <param name="ParentColumns">参照先（親）の被参照列名（宣言順。子側と同数・同順）</param>
/// <param name="OnDelete">親行削除時の参照アクション</param>
/// <param name="OnUpdate">親キー更新時の参照アクション</param>
public sealed record TableRebuildForeignKey(
    string ConstraintName,
    IReadOnlyList<string> ChildColumns,
    string ParentTable,
    IReadOnlyList<string> ParentColumns,
    ForeignKeyReferentialAction OnDelete,
    ForeignKeyReferentialAction OnUpdate
);
