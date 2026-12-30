using System.Text.RegularExpressions;
using QuickER.Dialects;
using QuickER.Model;

namespace QuickER.Provider;

/// <summary>
/// 列順同期（列の並び替え）を DB 方言がどう実現できるかを表す区分
/// </summary>
public enum ColumnReorderMode
{
    /// <summary>列順の同期は非対応（差分検知時は案内表示のみ）</summary>
    None,

    /// <summary><c>ALTER TABLE ... MODIFY ... AFTER</c> など、逐次 DDL で直接並び替えられる（MySQL）</summary>
    Native,

    /// <summary>テーブル再構築（新テーブル作成 → データ移送 → 入替）が必要（SQLite）</summary>
    Rebuild,
}

/// <summary>
/// 制約名（外部キー・主キー・一意制約）が DB のどの範囲で重なってはいけないかの区分
/// </summary>
/// <remarks>
/// 判定は <see cref="SyncDialectCapabilities.ConstraintNamesCollide"/>。足す制約の名前を、同期の後も残る図の外部キー・一意制約、図に入らない
/// DB の制約（主キーの実際の名前・取込が図へ入れなかった制約＝<see cref="SyncPlanContext.UnmodeledConstraintNames"/>）、同じ計画が作る
/// ほかの制約の名前と比べる。DDL の入口（<see cref="SqlNameDuplicates.ValidateConstraintNames"/>）は、図の制約どうしを同じ範囲で比べる。
/// </remarks>
public enum ConstraintNameScope
{
    /// <summary>制約名を保存しないので重ならない（SQLite）</summary>
    None,

    /// <summary>外部キー・主キー・一意制約の名前がスキーマで 1 つの範囲を持つ（SQL Server・Oracle）</summary>
    Schema,

    /// <summary>
    /// 主キー・一意制約の名前はスキーマで（索引の名前になる）、外部キーの名前は表で一意。同じ表の制約は種類をまたいで重ならない
    /// （PostgreSQL）
    /// </summary>
    KeysInSchemaForeignKeysInTable,

    /// <summary>
    /// 外部キーの名前はスキーマで一意。同じ表の中では、外部キーと一意制約の名前も種類をまたいで重ならない（外部キーの列に索引が
    /// 無ければ、DB が外部キーと同じ名前の索引を作り、一意制約の索引の名前とぶつかる）。別の表の一意制約どうしは重なってよい（MySQL）
    /// </summary>
    /// <remarks>
    /// 外部キーの列を先頭に持つ索引が既にあれば DB は索引を作らず、同じ表の一意制約と名前を共有できる。図のキー（主キー・一意制約）が
    /// 先頭に持つと分かる外部キーだけを重ならないとみなす（<see cref="ConstraintNameUse.UsesExistingIndex"/>）。取込は一意でない索引を
    /// 持たないので、それだけが支える外部キーは重なるとみなす（保守側）。同じ列の別の外部キーが自動で作った索引は、後の外部キーの名前の
    /// 索引に置き換わるので、支えに数えない。
    /// </remarks>
    ForeignKeysInSchemaAnyInTable,
}

/// <summary>
/// 外部キーを張ったままの列で、可変長の型（varchar・varbinary など）の長さを伸ばす変更を DB が受けるかの区分
/// </summary>
/// <remarks>
/// 列の変更で外部キーを外し直す方言（<see cref="SyncDialectCapabilities.AlterColumnRequiresForeignKeyRebuild"/>）で、計画が外し直さずに残す
/// 外部キー（同期後に両端の型が食い違う外部キー）の列を伸ばす文が、必ず断られる文か（前寄せの対象か）を決める
/// （<see cref="Sync.Assessment.Refusals.FindCertain"/>）。2026-11-26 のコンテナでの実測。
/// </remarks>
public enum ForeignKeyColumnWidening
{
    /// <summary>外部キーを張ったままの列の型の変更をどれも断る（SQL Server の Msg 5074）</summary>
    Refused,

    /// <summary>可変長の型を伸ばす変更を受ける（PostgreSQL・Oracle・SQLite）</summary>
    Accepted,

    /// <summary>
    /// 可変長の型を伸ばし、長さの頭のバイト数（255 バイト以下は 1 バイト・256 バイト以上は 2 バイト）が変わらない変更だけを受ける。
    /// 縮小・固定長の型・頭のバイト数が変わる変更は断る（MySQL の 1832）
    /// </summary>
    /// <remarks>
    /// バイト数は列の文字集合の最大バイト数で決まるので、文字数だけでは判定できない（utf8mb4 は 63 文字まで・latin1 は 255 文字までが
    /// 1 バイトの頭）。計画は取込が読む列の最大バイト数の事実（<see cref="SchemaImportResult.ColumnByteLengths"/>）で判定し、事実の無い列と、
    /// 型の表記の括弧の後ろ（文字集合の指定など）を変える変更は受けると数えない（保守側）。
    /// </remarks>
    WithinLengthPrefix,
}

/// <summary>
/// 外部キーを張ったまま片方の端の列の型を変える文で、両端の型の組（子の型・親の型）を DB が受けるかの答え
/// </summary>
/// <remarks>
/// 必ず断られる文の判定（<see cref="Sync.Assessment.Refusals.FindCertain"/>）が、列の変更で外部キーを外し直さない方言で読む。
/// 断ると言い切れる組（<see cref="Refuses"/>）の文は必ず断られる文に数え、言い切れない組（<see cref="Unknown"/>）の文は断られるとみなす文に数える
/// （必ず断られる文が無いときだけ先頭へ移す）。
/// </remarks>
public enum ForeignKeyTypeVerdict
{
    /// <summary>DB が受ける（コンテナでの実測）</summary>
    Accepts,

    /// <summary>DB が必ず断る（コンテナでの実測）</summary>
    Refuses,

    /// <summary>言い切れない（測っていない型の系統か、行の値で答えが変わる組）</summary>
    Unknown,
}

/// <summary>
/// 外部キーを足す文で、両端の型の組（子の型・親の型）を DB が受けるかの答え
/// </summary>
/// <remarks>
/// 列を変える文の答え（<see cref="ForeignKeyTypeVerdict"/>）とは別に持つ。Oracle は N 付きの型と N の無い型の組を、足す文では断り、
/// 外部キーを張ったままの列の変更では受ける。行を断る答えを 2 つに分けるのは、付け直してよいかが逆になるため（<see cref="RefusesLaterRows"/> は
/// 付け直しが通り、<see cref="RefusesExistingRows"/> は行のある表で断られて外部キーが消えたまま残る）。
/// </remarks>
public enum ForeignKeyAdditionVerdict
{
    /// <summary>DB が受け、親と同じ値の子の行も入る（コンテナでの実測）</summary>
    Accepts,

    /// <summary>行のある表へも付くが、付けた後に、親と同じ値の子の行を断ることがある（Oracle の CHAR の長さ違いなど）</summary>
    RefusesLaterRows,

    /// <summary>行の無い表へは付くが、親と同じ値の子の行があると、足す文を断ることがある（MySQL の桁の違う小数など）</summary>
    RefusesExistingRows,

    /// <summary>足す文を必ず断る（コンテナでの実測）</summary>
    Refuses,

    /// <summary>言い切れない（測っていない型の系統を含む組）</summary>
    Unknown,
}

/// <summary>
/// 外部キーを支える親のキーを外したとき、ほかのキーが残れば外部キーが残るかの区分（2026-12-03 のコンテナでの実測）
/// </summary>
/// <remarks>
/// <para>
/// DDL を 1 文ずつ暗黙にコミットする方言で、残す外部キーを支えうるキーを外す文が必ず断られるか（前寄せの対象か）を決める
/// （<see cref="Sync.Assessment.Refusals.FindCertain"/>）。支えうるかの判定（<see cref="Sync.State.PlanFacts.CanSupportForeignKey"/>）は
/// この区分を読まない。支えうるかは多めに数えても余分な警告・外し直しが出るだけだが、残るキーが支えるかを多めに数えると、断られる
/// キーの削除を見逃す。
/// </para>
/// <para>
/// 前寄せはトランザクションで DDL を流す方言（<see cref="SyncDialectCapabilities.TransactionalDdl"/>）では走らないので、PostgreSQL・
/// SQL Server の値は計画に読まれない（流れても取込が結び付き先の事実を埋めないので、残るキーを支えに数えない保守側に倒れる）。
/// </para>
/// </remarks>
public enum ForeignKeySupportAfterKeyDrop
{
    /// <summary>
    /// 外部キーは作ったときに列集合の同じキー 1 つへ結び付き（並びは方言による）、そのキーを外す文は、ほかのキーが残っても断られる
    /// （Oracle の ORA-02273・PostgreSQL・SQL Server の Msg 3725）。結び付いていないキーを外す文は通る
    /// </summary>
    /// <remarks>
    /// どのキーに結び付くかは作った順で決まり、図から推定できないので、計画は取込の事実
    /// （<see cref="SchemaImportResult.ForeignKeyBindings"/>）で判定する。事実の無い外部キーは、残るキーを支えに数えない（保守側）。
    /// </remarks>
    BoundKey,

    /// <summary>
    /// 外部キーはキーに結び付かず、参照する列と列も並びも同じ主キー・一意制約が 1 つでも残れば、ほかのキーを外す文は通る
    /// （最後の 1 つを外す文は MySQL の 1553）
    /// </summary>
    /// <remarks>
    /// <para>
    /// MySQL 8.4 の既定（<c>restrict_fk_on_non_standard_key=ON</c>）の事実で、参照する列を先頭に持つ長いキーと一意でない索引は、残っても
    /// 外部キーを支えない。外すキーは、参照する列を同じ並びで先頭に持つものを支えうるとみなす（OFF や 8.0 で作った非標準キーの外部キーは
    /// 長いキーだけに支えられうる）。
    /// </para>
    /// <para>
    /// OFF の DB と、取込が持ち帰らない一意でない索引が支える DB では、通るキーの削除も断られると数える（保守側。前寄せした文が先頭で
    /// 通るだけで、外した制約は残らない）。
    /// </para>
    /// </remarks>
    SameColumnsInOrder,
}

/// <summary>
/// 計算列（生成列）を新しく主キーへ入れる変更を DB が受けるかの区分（2026-11-29 のコンテナ・実ファイルでの実測）
/// </summary>
/// <remarks>
/// 図は計算列の式と、永続か仮想かを持たない（取込が図へ持ち帰るのは計算列の印 <see cref="Column.IsComputed"/> と NULL 許容だけ）。
/// 断る方言では、計画がその主キーの変更を、必ず断られる変更として名指しする（<see cref="RefusedChangeReason.ComputedColumnInPrimaryKey"/>）。
/// </remarks>
public enum ComputedColumnInPrimaryKey
{
    /// <summary>
    /// どの計算列も主キーへ入れられる（PostgreSQL の STORED・Oracle の仮想列は NULL 許容でも、主キーの付与が列を NOT NULL にする）。
    /// SQLite はテーブル再構築が生成列を普通の列として作り直す（式を落とすことを告げる）ので、この区分に置く
    /// </summary>
    Accepted,

    /// <summary>
    /// NULL 許容の計算列を主キーへ入れられない（SQL Server の 8111。計算列は ALTER COLUMN で NOT NULL にできない＝4928）。
    /// NOT NULL の計算列（永続化した NOT NULL・いちばん外側が ISNULL の非永続）は入れられる
    /// </summary>
    RefusedWhenNullable,

    /// <summary>
    /// 仮想の生成列を主キーへ入れられない（MySQL の 3106）。永続（STORED）の生成列は入れられる。どちらかは取込の事実
    /// （<see cref="SyncPlanContext.VirtualGeneratedColumns"/>）で見分ける
    /// </summary>
    RefusedWhenVirtual,
}

/// <summary>
/// DB 方言がスキーマ同期でどこまで表現できるかを宣言するケーパビリティ
/// </summary>
/// <remarks>
/// <para>
/// <see cref="SyncPlanner"/> がこの宣言を参照し、逐次 DDL で表現できない変更
/// （SQLite のテーブル再構築・MySQL のネイティブ列順変更など）をセクションへ振り分ける。
/// </para>
/// <para>
/// 全プロパティが <c>required</c> で既定値を持たない（方言が書き忘れた項目が既定値の側へ黙って倒れないため。
/// <c>SyncDialectCapabilitiesNoDefaultsTests</c> が固定）。
/// </para>
/// </remarks>
public sealed partial record SyncDialectCapabilities
{
    /// <summary><c>ALTER COLUMN</c>（型 / NULL 制約の変更）を逐次 DDL で実行できるか</summary>
    public required bool SupportsAlterColumn { get; init; }

    /// <summary>外部キーの <c>ADD</c> / <c>DROP CONSTRAINT</c> を逐次 DDL で実行できるか</summary>
    public required bool SupportsForeignKeyAlter { get; init; }

    /// <summary>テーブル / 列コメント（説明）を設定する機構を持つか</summary>
    public required bool SupportsDescriptions { get; init; }

    /// <summary>
    /// 列定義変更（<c>ALTER COLUMN</c>）の前に、その列が関与する外部キーを一旦外す必要があるか
    /// </summary>
    /// <remarks>
    /// SQL Server は FK に参加している列の型を変更しようとすると依存エラー（Msg 5074）になり、MySQL も外部キーの
    /// 両端の列の型変更を拒否する（参照する列と参照される列の型が食い違う状態を一瞬も許さない）ため、両方言とも <c>true</c>。
    /// <c>true</c> の方言では <see cref="SyncPlanner"/> が該当 FK の DROP / ADD を自動で計画へ注入する
    /// （ユーザーが明示的に DROP を選択している FK は対象外＝二重削除も再作成もしない。同期後に両端の列の型が
    /// 一致しない FK も対象外＝付け直しが必ず失敗するため、外さずに列定義変更の時点で失敗させて警告する）。
    /// </remarks>
    public required bool AlterColumnRequiresForeignKeyRebuild { get; init; }

    /// <summary>
    /// 列定義変更（<c>ALTER COLUMN</c>）の前に、その列を構成列に持つ主キー・一意制約を一旦外す必要があるか
    /// </summary>
    /// <remarks>
    /// SQL Server は主キー・一意制約の構成列の型を変えようとすると依存エラー（Msg 5074）になるため <c>true</c>。
    /// <c>true</c> の方言では <see cref="SyncPlanner"/> が、構成列が変わる主キー・一意制約を同じ構成のまま
    /// 外して付け直す項目を計画へ注入する。MySQL は <c>MODIFY</c> で構成列の型を変えられるうえ、一意索引が
    /// 外部キーを支えていると外す段で失敗する（エラー 1553）ため <c>false</c>。
    /// </remarks>
    public required bool AlterColumnRequiresKeyConstraintRebuild { get; init; }

    /// <summary>
    /// 外部キーが、子列を先頭に持つ索引を必要とするか（その索引を外す前に外部キーを一旦外す必要があるか）
    /// </summary>
    /// <remarks>
    /// MySQL は外部キーの子列を先頭に持つ索引を必須とし、旧主キー・削除する一意制約の索引がその唯一の索引だと、
    /// <c>DROP PRIMARY KEY</c> / <c>DROP INDEX</c> がエラー 1553 になるため <c>true</c>。<see cref="SyncPlanner"/> は、
    /// 子列がそれらの索引の先頭に乗る外部キーを外して付け直す（付け直しのとき MySQL が必要な索引を自動で作る）。
    /// </remarks>
    public required bool ForeignKeyRequiresLeadingIndex { get; init; }

    /// <summary>外部キー制約名が DB に永続化されるか（SQLite は制約名が合成名で永続化されない）</summary>
    public required bool PersistsForeignKeyConstraintNames { get; init; }

    /// <summary>列順同期の実現方式</summary>
    public required ColumnReorderMode ColumnReorder { get; init; }

    /// <summary>
    /// 型表記を「その表記で宣言した列を取り込むと返る表記」へ寄せる関数（DB が宣言の綴りをそのまま返す方言は恒等）
    /// </summary>
    /// <remarks>
    /// <para>
    /// DB は宣言の綴りをそのまま保存するとは限らない（SQL Server の <c>numeric(18,0)</c> は <c>numeric(18)</c>、
    /// PostgreSQL の <c>timestamp</c> は <c>timestamp(6)</c> として返る）。図・型の選択肢・<c>TryFormat</c> の表記と
    /// 取込の表記をそのまま比べると、適用しても消えない <c>ALTER COLUMN</c> が出続けるため、差分の型比較
    /// （<see cref="AreSameType"/>）は両側をこの関数に通してから比べる。
    /// </para>
    /// <para>
    /// 実体は方言ごとの静的関数（<c>{方言}TypeNotation.Normalize</c>）で、取込側も同じ関数を通す＝ここは配線だけ。
    /// 契約は「取込の出力は不動点（正規化しても変わらない）」「冪等」の 2 つ。
    /// </para>
    /// </remarks>
    public required Func<string, string> NormalizeTypeNotation { get; init; }

    /// <summary>外部キーの <c>ON UPDATE</c> 句を持つか（Oracle は持たない）</summary>
    /// <remarks>
    /// <c>false</c> の方言では差分の比較で図側の <c>ON UPDATE</c> を <c>NO ACTION</c> へ畳む
    /// （<see cref="EffectiveOnUpdate"/>）。畳まないと、DB が表せない参照アクションの差分が同期しても消えない。
    /// </remarks>
    public required bool SupportsOnUpdateAction { get; init; }

    /// <summary>外部キーの参照アクション <c>SET DEFAULT</c> が効くか（Oracle は持たず、MySQL の InnoDB は受け付けても効かない）</summary>
    /// <remarks>
    /// <c>false</c> の方言では差分の比較で <c>ON DELETE</c> / <c>ON UPDATE</c> の <c>SET DEFAULT</c> を <c>NO ACTION</c> へ畳む
    /// （<see cref="EffectiveOnDelete"/> / <see cref="EffectiveOnUpdate"/>）。MySQL は <c>SET DEFAULT</c> を宣言として保存するが、
    /// 親を消すと外部キーエラーになる＝実際の動きは <c>NO ACTION</c>（<c>RESTRICT</c>）と同じ。
    /// </remarks>
    public required bool SupportsSetDefaultAction { get; init; }

    /// <summary>
    /// 参照アクション <c>SET DEFAULT</c> の外部キーを作るのに、NOT NULL の子の列の DEFAULT 制約が要るか（SQL Server）
    /// </summary>
    /// <remarks>
    /// SQL Server は NOT NULL の子の列に DEFAULT 制約が無いと <c>SET DEFAULT</c> の外部キーを作れない（エラー 1762。NULL を許す
    /// 子の列では作れ、動きは <c>SET NULL</c> と同じ）。図は列の既定値を持たないので、<c>true</c> の方言では
    /// <see cref="SyncPlanner"/> が、選んだ外部キーの追加・作り直しのうちこの形のものを
    /// <see cref="SyncPlanWarningKind.SetDefaultOnNotNullColumn"/> で名指しする（DB 側の列に DEFAULT 制約があれば通るので、
    /// 実行は止めない）。
    /// </remarks>
    public required bool SetDefaultRequiresColumnDefault { get; init; }

    /// <summary>
    /// 参照アクション <c>SET NULL</c> の外部キーを作るのに、子の列が NULL を許すことが要るか（SQL Server・MySQL）
    /// </summary>
    /// <remarks>
    /// <para>
    /// SQL Server は NOT NULL の子の列への <c>SET NULL</c> の外部キーを作れない（<c>CREATE TABLE</c>・<c>ALTER TABLE ADD</c>、
    /// <c>ON DELETE</c>・<c>ON UPDATE</c> のどれもエラー 1761）。MySQL も作れない（同じ 4 通りがエラー 1830。外部キーを張ったまま
    /// 子の列を NOT NULL にする <c>MODIFY</c>・主キーへ加える <c>ADD PRIMARY KEY</c> も 1830）。いずれもコンテナで確認した。
    /// </para>
    /// <para>
    /// PostgreSQL・Oracle・SQLite は作れる（<c>false</c>）が、参照される親の行の削除・キーの更新が NOT NULL の違反で失敗する
    /// （PostgreSQL は 23502・Oracle は ORA-01407・SQLite は 19。Oracle は <c>ON UPDATE</c> を持たない）。
    /// </para>
    /// <para>
    /// <see cref="SyncPlanner"/> は、同期後に子の列が NOT NULL になる <c>SET NULL</c> の外部キーを
    /// <see cref="SyncPlanWarningKind.SetNullOnNotNullColumn"/> で名指しする。<c>true</c> の方言では、選んだ追加・作り直しを
    /// 必ず断られる変更として名指しし（<see cref="RefusedChangeReason.ChildColumnNotNullable"/>）、DB にある外部キーは外し直さない。
    /// </para>
    /// </remarks>
    public required bool SetNullRequiresNullableChildColumn { get; init; }

    /// <summary>ドットを含む表名（<c>schema.table</c>）を、スキーマ付きの表として扱えるか（SQLite は扱えない）</summary>
    /// <remarks>
    /// SQLite は <c>"a"."b"</c> を「添付したデータベース a の表 b」と読むので、a を添付していない限り、その表を触る文は
    /// 失敗する（unknown database）。<c>false</c> の方言では <see cref="SyncPlanner"/> が、選んだ項目が触れるドット付きの表を
    /// <see cref="SyncPlanWarningKind.SchemaQualifiedTableName"/> で名指しする（添付していれば通るので、実行は止めない）。
    /// </remarks>
    public required bool SupportsSchemaQualifiedTableNames { get; init; }

    /// <summary>
    /// 列の型を変える同期が DB の既定値を保つので、既定値が新しい型に合うかを確かめる必要があるか
    /// （SQLite 以外の 4 方言）
    /// </summary>
    /// <remarks>
    /// 図は既定値を持たないので、同期は DB の既定値をそのまま保つ（SQL Server は DEFAULT 制約を外して付け直し、
    /// MySQL は実行時のカタログから列定義を組み直す）。既定値が新しい型に合わないと、同期そのもの（PostgreSQL・Oracle は
    /// 型の変更で既定値を新しい型へ変換し、MySQL はエラー 1067 で断る）か、既定値を使う行の追加（SQL Server は
    /// 付け直しで既定値を確かめない）が失敗する。SQLite はテーブルの再構築で既定値を落とすので <c>false</c>
    /// （落とすことは再構築の警告が告げる）。<c>true</c> の方言では
    /// <see cref="SyncPlanner"/> が、取込で分かった既定値（<see cref="SyncPlanContext.ColumnDefaults"/>）のある列の型の種類
    /// （括弧より前の基本の名前）を変える列の変更を <see cref="SyncPlanWarningKind.DefaultOnColumnTypeKindChange"/> で名指しする。
    /// </remarks>
    public required bool ChecksDefaultOnColumnTypeChange { get; init; }

    /// <summary>
    /// 列の型の種類（方言の正規化を通した、括弧より前の基本の名前）の変更を、列の値が全部 NULL か行 0 のときだけ受け付けるか（Oracle）
    /// </summary>
    /// <remarks>
    /// Oracle は行のある列の型の種類を変えられない（ORA-01439）。判定は <see cref="RequiresEmptyColumn"/>。種類の判定は基本の名前で行うが、
    /// 同じ系統の固定長と可変長の文字列の入れ替え（<c>CHAR</c> と <c>VARCHAR2</c>・<c>NCHAR</c> と <c>NVARCHAR2</c>）で長さを下げないものは、
    /// Oracle が値のあるまま受け付ける（コンテナで確認）ので数えない。
    /// </remarks>
    public required bool TypeKindChangeRequiresEmptyColumn { get; init; }

    /// <summary>
    /// 数・日時・期間の同じ種類の型どうしの変更（精度・スケール・整数部の桁・時間帯の有無）のうち、広げると言い切れない
    /// もの（<see cref="WidensType"/> が偽）を、列の値が全部 NULL か行 0 のときだけ受け付けるか
    /// （Oracle）
    /// </summary>
    /// <remarks>
    /// Oracle は行のある列の数値の精度・スケールを下げられず（ORA-01440）、日時・期間の桁も下げられず（ORA-30082）、
    /// 時間帯の有無も変えられない（ORA-01439）。
    /// 値が新しい型に収まるかを問わない。ほかの方言は値が収まれば通す（収まらない値はデータの都合の失敗）ので <c>false</c>。
    /// 判定は <see cref="RequiresEmptyColumn"/>。
    /// </remarks>
    public required bool PrecisionDecreaseRequiresEmptyColumn { get; init; }

    /// <summary>
    /// 既定値の無い NOT NULL の列（引数は足す列の型）を行のある表へ足したときに、DB が既存の行をどう扱うか（MySQL のほかの 4 方言は型に依らず
    /// 断る）
    /// </summary>
    /// <remarks>
    /// 図は既定値を持たないので、同期が足す NOT NULL の列はどれも既定値が無い。行のある表への追加を SQL Server（4901）・PostgreSQL（23502）・
    /// Oracle（ORA-01758）・SQLite（Cannot add a NOT NULL column with default value NULL）は断り、MySQL は型で割れる（日付・空間の型は断り、
    /// <c>timestamp</c> は使えない日時で、ほかの型は暗黙の既定値で埋めて通す）。計画は表の行の有無を見ないので、断る追加は、暗黙コミットの方言で
    /// この追加を挟んで外して付け直す制約を名指しし（<see cref="SyncPlanWarningKind.ConstraintRebuildAroundRowDependentChange"/>）、使えない日時で
    /// 埋めうる追加は列を名指しする（<see cref="SyncPlanWarningKind.AddedTimestampMayFillZeroDate"/>）。
    /// </remarks>
    public required Func<string, AddedNotNullColumnFill> FillOfAddedNotNullColumn { get; init; }

    /// <summary>型の無い列を作れるか（SQLite だけ）</summary>
    /// <remarks>
    /// <c>false</c> の方言では <see cref="SyncPlanner"/> が、図で型の無い列の追加・変更と、その列を持つ表の追加を計画から外して
    /// <see cref="SyncPlanWarningKind.ColumnWithoutType"/> で名指しする。DDL は入口で図全体を断る（<see cref="SqlColumnTypePresence"/>）。
    /// </remarks>
    public required bool AllowsColumnWithoutType { get; init; }

    /// <summary>
    /// 列の型の変更（引数は DB の今の型・変えた後の型。どちらも綴りのまま）が、行のある列でも必ず通ると型だけで言い切れるか
    /// </summary>
    /// <remarks>
    /// <para>
    /// 言い切れない組は偽にする（知らない型の組は、断られうる変更として名指しされる側に倒れる）。桁を省いた綴りの意味や、行があるだけで断る組は
    /// 方言ごとに違うので、方言が宣言する。方言をまたいで使う証明は <see cref="TypeWidening"/>。
    /// </para>
    /// <para>
    /// <see cref="NarrowsType"/> と <see cref="RequiresEmptyColumn"/> が読む。計画がこの 2 つを読むのは DDL を暗黙にコミットする方言
    /// （<see cref="TransactionalDdl"/> が <c>false</c>）だけなので、ほかの方言は共通の証明だけを宣言する。
    /// </para>
    /// </remarks>
    public required Func<string, string, bool> WidensType { get; init; }

    /// <summary>
    /// 表の行を写し直す文が、変えない列の値も確かめ直して断りうる型（引数は列の型。MySQL の <c>date</c>・<c>datetime</c>・<c>timestamp</c>）か
    /// </summary>
    /// <remarks>
    /// <para>
    /// MySQL は列の型の変更・外部キーの追加（子の表）・主キーの解除で表の行を写し直し、そのときほかの列の値も今の設定で確かめるので、使えない
    /// 日付 <c>0000-00-00</c> を持つ表では、日付と関係の無い列の <c>int</c> → <c>bigint</c> も断られる（1292）。設定の違うサーバーや古い版で
    /// 入った値で起き、計画は値を見ない。ほかの 4 方言は、変えない列の値を確かめ直さない。
    /// </para>
    /// <para>
    /// 計画は、この型の列を持つ表のそれらの文を既存の行で断られうる文に数え、暗黙コミットの方言では挟んで外して付け直す制約を名指しする
    /// （<see cref="SyncPlanWarningKind.ConstraintRebuildAroundRowDependentChange"/>）。真にする方言は、行を写し直さずに済む変更を
    /// <see cref="WidensForeignKeyColumnInPlace"/> で答えられること（<see cref="ForeignKeyColumnWidening.WithinLengthPrefix"/>）。
    /// </para>
    /// </remarks>
    public required Func<string, bool> RevalidatesOnRowCopy { get; init; }

    /// <summary>索引のキーと 1 行の長さの上限（MySQL だけ。計画が上限を見ない方言は null）</summary>
    /// <remarks>
    /// <para>
    /// MySQL は、キーの列の合計が 3,072 バイトを超える列の変更・キーの付与・表の追加（1071）と、行の列の合計が 65,535 バイトを超える列の変更・
    /// 列の追加・表の追加（1118）を、行の値に依らず断る。DDL を 1 文ずつコミットするので、先に外した外部キー・一意制約が消えたまま残る。
    /// </para>
    /// <para>
    /// Oracle は、同期で長くできる列の範囲ではキーの長さで断らない（主キー <c>VARCHAR2(4000)</c> と一意制約 2 列分の実測）。ほかの 3 方言は、
    /// 断られれば同期の全体が巻き戻る。
    /// </para>
    /// </remarks>
    public required LengthLimits? LengthLimits { get; init; }

    /// <summary>
    /// 計算列・生成列の式が参照する列の変更を、データに依らず断るか（SQL Server・PostgreSQL・Oracle）
    /// </summary>
    /// <remarks>
    /// SQL Server は式が参照する列の ALTER COLUMN を断り（列が依存している）、PostgreSQL は型の変更を（0A000）、Oracle は MODIFY を
    /// （ORA-54031）断る。MySQL は式を保って通し、SQLite は表を作り直すので断らない。図は式がどの列を参照するかを持たないので、計画は
    /// DB に計算列のある表の普通の列の変更を、表の単位で保守側に断られうる文として数え、暗黙コミットの方言では挟んで外して付け直す制約を
    /// 名指しする（<see cref="SyncPlanWarningKind.ConstraintRebuildAroundRowDependentChange"/>）。
    /// </remarks>
    public required bool AlterColumnBlockedByComputedColumn { get; init; }

    /// <summary>計算列・生成列の型を、式を保ったまま変えられるか（PostgreSQL と MySQL）</summary>
    /// <remarks>
    /// <para>
    /// 意味モデルは計算列の式を持たないので、図からは式を書けない。PostgreSQL は <c>ALTER COLUMN ... TYPE</c> が生成列の
    /// 式を保ったまま型だけを変える。MySQL は列の変更（<c>MODIFY</c>）を実行時のカタログから組み直すので、生成列の式と種別
    /// （<c>VIRTUAL</c> / <c>STORED</c>）を書き直して型だけを変える（式を書かない <c>MODIFY</c> なら、<c>STORED</c> は式を
    /// 落として普通の列になり、<c>VIRTUAL</c> はエラー 3106 で断られる）。SQL Server は計算列を <c>ALTER COLUMN</c> できずに
    /// 失敗する。SQLite の再構築は式を落とし、Oracle も式を書かない変更はできない。
    /// </para>
    /// <para>
    /// <c>false</c> の方言では、計算列の型の差分を選択できない案内項目にする（<see cref="SchemaDiffService"/>）。
    /// NULL 許容は方言に依らず差分に出さない（計算列の NULL 許容は式が決める性質）。
    /// </para>
    /// </remarks>
    public required bool SupportsComputedColumnTypeChange { get; init; }

    /// <summary>計算列（生成列）を新しく主キーへ入れる変更を DB が受けるか（区分は <see cref="Provider.ComputedColumnInPrimaryKey"/>）</summary>
    /// <remarks>
    /// <see cref="Provider.ComputedColumnInPrimaryKey.Accepted"/> 以外の方言では、選んだ主キーの変更のうち、DB の今の主キーに無い計算列を
    /// 新しい主キーへ入れ、その列を DB が断る（<see cref="Provider.ComputedColumnInPrimaryKey.RefusedWhenVirtual"/> は仮想の生成列・
    /// <see cref="Provider.ComputedColumnInPrimaryKey.RefusedWhenNullable"/> は NULL 許容の計算列）ものを、計画が必ず断られる変更として
    /// 名指しし、暗黙コミットの方言（MySQL）では主キーを外さずに止まる並びにする。主キーに入る計算列へは、どの方言でも NOT NULL 化の列の変更を足さない
    /// （計算列は ALTER COLUMN で変えられない方言がある。受ける方言の主キーの付与は列を NOT NULL にする）。
    /// </remarks>
    public required ComputedColumnInPrimaryKey ComputedColumnInPrimaryKey { get; init; }

    /// <summary>主キーと同じ列を同じ並びで持つ一意制約を作れるか（SQLite と Oracle は作れない）</summary>
    /// <remarks>
    /// SQLite は主キーと同じ並びの <c>UNIQUE</c> を主キーの索引にまとめ、取り込んでも現れない（差分が永久に消えない）。
    /// Oracle は ORA-02261 で断る。<c>false</c> の方言では、図の主キーと同じ並びの一意制約の追加を、
    /// 選択できない案内項目にする（<see cref="SchemaDiffService"/>）。主キーが一意性を保証するので、失うものは無い。
    /// 並び（主キーの実効順と一意制約の宣言順）の違う一意制約は、5 方言とも主キーと別の制約・索引として持つ
    /// （Oracle 23 のコンテナ・SQLite 3.49 の実ファイルで確認）ので、この値に依らず作る。比べ方は
    /// <see cref="UniqueConstraintNaming.IsSameColumnList"/>。
    /// </remarks>
    public required bool SupportsUniqueConstraintOnPrimaryKey { get; init; }

    /// <summary>
    /// 複合外部キーが参照する列の並びが、参照先の主キー・一意制約の列の並びと一致する必要があるか（SQL Server・MySQL）
    /// </summary>
    /// <remarks>
    /// <para>
    /// SQL Server（Msg 1776）と MySQL（Missing unique key）は、参照する列の並びがキーの列の並びと違うと外部キーを作れない。
    /// PostgreSQL・Oracle・SQLite は列の集合が一致すれば並びを問わない（いずれもコンテナ・実ファイルで確認）。
    /// </para>
    /// <para>
    /// 差分はこの値に依らず列ペアを並びを見ずに比べる（<see cref="SchemaDiffService"/>）。<c>true</c> の方言の DDL は、
    /// 列ペアを参照先のキーの並びへ並べ替えて出す（<see cref="ForeignKeyColumnOrder"/>・扱いの表の DDL のマス）。
    /// 同期も、計画が外部キーの追加（明示の追加・作り直し・主キーの変更などに伴う暗黙の付け直し）を参照先の同期後のキーの
    /// 並びへ並べ替える（扱いの表の同期のマス）。候補キーの証明
    /// （<see cref="SyncPlanWarningKind.ForeignKeyNotOnCandidateKey"/>・<see cref="SyncPlanWarningKind.ForeignKeyRebuildMayLoseCandidateKey"/>）
    /// は、この値に依らず列の集合で比べる。
    /// </para>
    /// </remarks>
    public required bool ReferencedKeyRequiresSameColumnOrder { get; init; }

    /// <summary>
    /// 外部キーを支える親のキーを外したとき、ほかのキーが残れば外部キーが残るかの区分（Oracle・PostgreSQL・SQL Server は結び付いた
    /// キー 1 つ・MySQL は参照する列と列も並びも同じキー・SQLite は宣言しない＝<c>null</c>）
    /// </summary>
    /// <remarks>
    /// SQLite はテーブル再構築の方言で、キーを 1 つずつ外す文を持たない（前寄せを使わない）ので宣言しない。判定は
    /// <see cref="Sync.Assessment.Refusals.FindCertain"/> のキーの削除の腕だけが読む。結び付いたキー 1 つの方言で結びの事実
    /// （<see cref="SyncPlanContext.ForeignKeyBindings"/>）の無い外部キーは、外すキーに結んでいるとみなし、削除を断られるとみなす文に数える。
    /// </remarks>
    public required ForeignKeySupportAfterKeyDrop? ForeignKeySupportAfterKeyDrop { get; init; }

    /// <summary>外部キーの両端の文字列型が、長さだけ違っていてもよいか（SQL Server 以外の 4 方言）</summary>
    /// <remarks>
    /// PostgreSQL・MySQL・Oracle・SQLite は、外部キーの両端の文字列型の長さの違いを両方向とも許す
    /// （MySQL は文字集合・照合順序が同じであること。いずれもコンテナ・実ファイルで確認）。SQL Server は長さも一致しないと
    /// 外部キーを作れない（エラー 1753）。<c>true</c> の方言では、同期後の外部キーの両端の型の照合
    /// （<see cref="AreForeignKeyCompatibleTypes"/>）が長さだけの違いを食い違いとみなさない。食い違いとみなすと
    /// 外部キーを外し直さず、片側の長さを変える列の変更（MySQL のエラー 1832）や、主キーの変更に伴う付け直しが
    /// 不要に止まる。
    /// </remarks>
    public required bool ForeignKeyAllowsStringLengthDifference { get; init; }

    /// <summary>
    /// 外部キーの両端の整数型が、幅だけ違っていてもよいか（PostgreSQL・Oracle・SQLite）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 整数型は <c>smallint</c> / <c>int</c> / <c>integer</c> / <c>bigint</c>（<c>int2</c> / <c>int4</c> / <c>int8</c> を含む）と、小数部の無い
    /// <c>NUMBER(p)</c> / <c>NUMBER(p,0)</c>（Oracle の桁の違い）。PostgreSQL・Oracle は、どの向きでも幅の違う整数の外部キーを作れ、
    /// 張ったまま片方の列の幅を変えられる（コンテナで確認）。SQL Server（Msg 1778）・MySQL（エラー 3780）は幅も一致しないと作れない。
    /// SQLite は外部キーの型を検査しない。<c>true</c> の方言では、同期後の外部キーの両端の型の照合（<see cref="AreForeignKeyCompatibleTypes"/>）が
    /// 幅だけの違いを食い違いとみなさない。食い違いとみなすと、DB が受け入れる違いを偽の型の食い違いとして名指しし、外部キーを外し直さずに
    /// 主キーの解除や付け直しを止める。
    /// </para>
    /// <para>
    /// 宣言は「真なら DB が必ず受け入れる」保守側に置く。PostgreSQL・Oracle は小数の精度・浮動小数点・整数と小数の組など、整数の幅の
    /// 外の数値の違いも受け入れるが（PostgreSQL は向きによる）、宣言には含めない（食い違いとみなすので、名指しはするが同期は通る）。
    /// </para>
    /// </remarks>
    public required bool ForeignKeyAllowsIntegerWidthDifference { get; init; }

    /// <summary>
    /// 外部キーを張ったままの列で、可変長の型の長さを伸ばす変更を DB が受けるか（SQL Server は断る・MySQL は長さの頭のバイト数が
    /// 変わらないときだけ・ほかは受ける）
    /// </summary>
    /// <remarks>
    /// 列の変更で外部キーを外し直す方言で、計画が残す外部キー（同期後に両端の型が食い違う外部キー）の列を伸ばす文を、必ず断られる文
    /// （前寄せの対象）に数えるかを決める。受ける変更を前寄せすると、断られる文（相手の端の変更）が元の位置に残り、その間に外した制約が
    /// 消えたまま残る。判定は <see cref="Sync.Assessment.Refusals.FindCertain"/>。
    /// </remarks>
    public required ForeignKeyColumnWidening ForeignKeyColumnWidening { get; init; }

    /// <summary>
    /// 外部キーの両端の型の組（子の型・親の型。どちらも <see cref="NormalizeTypeNotation"/> を通した表記）のうち、
    /// <see cref="AreForeignKeyCompatibleTypes"/> が並べられないとする組を、外部キーを張ったまま片方の端の列を変える文で DB が受けるかの答え
    /// （外部キーの追加の判定には読まない）
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="AreForeignKeyCompatibleTypes"/> は「真なら DB が必ず受け入れる」保守側なので、偽の組の一部を DB は受け入れる。この宣言は組ごとの
    /// 実測の答えで、断ると測った組は <see cref="ForeignKeyTypeVerdict.Refuses"/>、受けると測った組は <see cref="ForeignKeyTypeVerdict.Accepts"/>、
    /// 測っていない系統を含む組と行の値で答えが変わる組は <see cref="ForeignKeyTypeVerdict.Unknown"/> を返す。必ず断られる文の判定
    /// （<see cref="Sync.Assessment.Refusals.FindCertain"/>）の、列の変更で外部キーを外し直さない方言の型の判定が読む（判定は
    /// <see cref="ForeignKeyTypeVerdictOf"/>）。Refuses の文は必ず断られる文に、Unknown の文は断られるとみなす文に数える（必ず断られる文が無いときだけ
    /// 先頭へ移す）。受ける組を前寄せすると、DB が受ける列の変更が先頭で通り、断られる文が後ろに残る。
    /// </para>
    /// <para>出典はコンテナでの実測（外部キーの追加と、外部キーを張ったまま片方の端の型を変える文）。</para>
    /// <list type="bullet">
    /// <item>SQL Server（1778・1753）：並べられない組をどれも断る（列の変更で外部キーを外し直す方言なので、製品の計画ではこの宣言は読まれない）。</item>
    /// <item>
    /// MySQL（3780）：両端が char・varchar どうし（固定長と可変長の入れ替えを含む）の組は受ける。整数と小数・小数と整数・文字列と整数・
    /// 浮動小数点数と小数・符号だけが違う整数は断る。精度・スケールの違う小数どうしは定義は作れるが、親と同じ値の子の行を断る（作る文も、
    /// 作った後の挿入も）ので、行の値で答えが変わる組として Unknown を返す。測っていない系統は Unknown。
    /// 列の変更で外部キーを外し直す方言なので、製品の計画ではこの宣言は読まれない。
    /// </item>
    /// <item>
    /// PostgreSQL（42804）：数値と文字列の組・子が小数で親が整数・子が浮動小数点数で親が整数か小数を断る。文字列どうし（char・varchar・text）と、
    /// 子が整数か小数で親が小数か浮動小数点数の組は受ける。測っていない系統（配列の型など）は Unknown。
    /// </item>
    /// <item>
    /// Oracle（ORA-02267）：測った系統と答えは <c>OracleForeignKeyTypes</c> の remarks と、実 DB で毎回確かめる表
    /// （<c>SyncPlanFuzzOracleTests.OracleVerdictCases</c>）。測っていない系統は Unknown。
    /// </item>
    /// <item>SQLite：外部キーの型を検査しないので、どの組も受ける。</item>
    /// </list>
    /// </remarks>
    public required Func<
        string,
        string,
        ForeignKeyTypeVerdict
    > IncompatibleForeignKeyTypeVerdict { get; init; }

    /// <summary>
    /// 外部キーの両端の違う型の組（子の型・親の型。どちらも <see cref="NormalizeTypeNotation"/> を通した表記）を、外部キーを足す文で DB が受けるかの答え
    /// </summary>
    /// <remarks>
    /// <para>
    /// 読むときは <see cref="ForeignKeyAdditionVerdictOf"/> を通す（同じ型の組はここへ来ない）。<see cref="ForeignKeyAdditionVerdict.Refuses"/> と
    /// <see cref="ForeignKeyAdditionVerdict.Accepts"/> は測った組と同じ系統の組だけに返し、測っていない系統を含む組は
    /// <see cref="ForeignKeyAdditionVerdict.Unknown"/> とする。Refuses を広げると、DB が受ける外部キーを「受け付けない」と知らせる。Accepts を
    /// 広げると、外して付け直した外部キーが消えたまま残る。
    /// </para>
    /// <para>
    /// 答えと実測の照合は <c>SyncPlanFuzzOracleTests.ProductAdditionVerdict_ForMeasuredAdditions_IsNeverLessCautious</c>（測った組の表は
    /// <c>SyncForeignKeyAdditionFacts</c>）。
    /// </para>
    /// <list type="bullet">
    /// <item>SQL Server（1778・1753）：違う型の組をどれも断る。</item>
    /// <item>PostgreSQL（42804）：<c>PostgreSqlForeignKeyTypes</c> の系統の組で答える。</item>
    /// <item>
    /// MySQL（3780・1452）：<c>MySqlForeignKeyTypes</c>。値を格納のバイトのまま比べるので、桁か精度だけが違う組は、付いても行を断ることがある。
    /// </item>
    /// <item>Oracle（ORA-02267・ORA-02291）：<c>OracleForeignKeyTypes</c>。固定長の文字列の長さか単位が違う組は、付いた後の行を断ることがある。</item>
    /// <item>SQLite：外部キーの型を検査しないので、どの組も受ける。</item>
    /// </list>
    /// </remarks>
    public required Func<
        string,
        string,
        ForeignKeyAdditionVerdict
    > DifferingForeignKeyTypesOnAddition { get; init; }

    /// <summary>
    /// 一意制約が、構成列の全部が NULL の行だけを検査の外に置き、一部が NULL の行は残りの列で比べるか（Oracle）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 2026-11-26 のコンテナでの実測：Oracle は全部が NULL 許容の一意制約 (v) の下に (v, w) = (NULL, 5) の行を 2 つ持て、その表へ (v, w) の
    /// 一意制約を足すと ORA-02299 で断る。一部の列が NOT NULL の一意制約の下には、一部が NULL の重複の行は入らない（2 行目の INSERT を断る）。
    /// PostgreSQL・MySQL・SQLite は NULL の行をどれも比べず、SQL Server は NULL どうしを等しいとみなすので、どちらも上位集合の一意制約は
    /// 既存の行で断られない。
    /// </para>
    /// <para>
    /// <c>true</c> の方言では、構成列が全部 NULL 許容の DB の一意制約を、それを含む一意制約の追加が既存の行で断られないことの証拠に使わない
    /// （<see cref="Sync.State.PlanFacts.HoldsInLiveRows"/>）。使うと、追加が断られたときに前後で外した制約が名指しされずに消えたまま
    /// 残る。主キーの付与には掛けない（新しい主キーの列は先に NOT NULL 化されるので、NULL の行があれば
    /// NOT NULL 化が先に断られて名指しされる）。
    /// </para>
    /// </remarks>
    public required bool UniqueConstraintComparesPartiallyNullKeys { get; init; }

    /// <summary>制約名（外部キー・一意制約）が DB のどの範囲で重なってはいけないか</summary>
    /// <remarks>
    /// SQL Server（2714）・Oracle（ORA-02264）はスキーマの全制約で、PostgreSQL は主キー・一意制約をスキーマ（42P07）・外部キーを表で、MySQL は
    /// 外部キーをスキーマ（1826）・一意制約を表で名前を重ねられない。SQLite は制約名を保存しない（いずれもコンテナ・実ファイルで確認）。
    /// <see cref="SyncPlanner"/> は、選んだ外部キー・一意制約の追加のうち、同期後も残る DB の制約とこの範囲で同じ名前
    /// （<see cref="ConstraintNamesDistinguishCase"/> の比べ方）になるものを、その制約の削除を前提にする項目として外し、<see cref="SyncPlanWarningKind.SelectedItemRequiresUnselectedItem"/> で名指しする
    /// （差分の既定の選び方は追加を選び、削除を選ばない。名前を保って制約を別の表へ移した図をそのまま流すと、追加が名前の重なりで断られる）。
    /// </remarks>
    public required ConstraintNameScope ConstraintNameScope { get; init; }

    /// <summary>DB が制約名の大文字小文字を区別するか（値の正本は <see cref="ConstraintNameCasing"/>）</summary>
    /// <remarks>
    /// 読むのは <see cref="ConstraintNamesCollide"/> だけ。DDL の入口（<see cref="SqlNameDuplicates.ValidateConstraintNames"/>）は、
    /// 同じ正本を方言名で引く。
    /// </remarks>
    public required bool ConstraintNamesDistinguishCase { get; init; }

    /// <summary>
    /// スキーマで修飾していない表名（<see cref="SchemaQualifiedName"/>）が属するスキーマの名前（SQL Server は <c>dbo</c>・PostgreSQL は
    /// <c>public</c>）。<c>null</c> は、既定のスキーマの名前を図が持たない方言（Oracle＝接続のユーザー・MySQL＝接続のデータベース・SQLite）
    /// </summary>
    /// <remarks>
    /// 制約名の範囲（<see cref="ConstraintNameScope"/>）はどれもスキーマの中だけなので、<see cref="ConstraintNamesCollide"/> は 2 つの表の
    /// スキーマが同じときだけ名前の重なりを数える（別のスキーマに同じ名前の一意制約・外部キーを持てることは 4 方言のコンテナで確認）。
    /// 修飾の無い名前は、この名前のスキーマとみなす。<c>null</c> の方言では、修飾の無い名前をどのスキーマとも同じとみなし（接続先の
    /// スキーマの名前を図が持たないので、重なりうる側に倒す）、修飾した名前どうしだけをスキーマの名前で比べる。
    /// SQL Server の取込は <c>dbo</c> の表を修飾せずに、PostgreSQL の取込は <c>public</c> の表を修飾せずに図へ入れる。
    /// </remarks>
    public required string? UnqualifiedTableSchema { get; init; }

    /// <summary>
    /// 同じ定義（子の表・親の表・列の組の集合）の外部キーを、名前を変えて 2 本持てるか（Oracle は持てない＝ORA-02275）
    /// </summary>
    /// <remarks>
    /// <c>false</c> の方言では <see cref="SyncPlanner"/> が、選んだ外部キーの追加のうち、同期後も残る DB の外部キーと定義が同じものを、その外部キーの
    /// 削除を前提にする項目として外し、<see cref="SyncPlanWarningKind.SelectedItemRequiresUnselectedItem"/> で名指しする（外部キーの名前だけを変えた図を
    /// 既定の選び方で流すと、新しい名前の追加だけが選ばれて断られる）。参照アクションは定義に数えない。
    /// </remarks>
    public required bool AllowsDuplicateForeignKeyDefinitions { get; init; }

    /// <summary>同期スクリプトの DDL がトランザクションで巻き戻るか（MySQL・Oracle は DDL を暗黙にコミットする）</summary>
    /// <remarks>
    /// <c>false</c> の方言では、途中の文が失敗すると前の文が適用されたまま残る（外部キーを外した後の付け直しが失敗すると、
    /// 外部キーが消えたまま残る）。docs の外部キーの付け直しの表が、この値を方言ごとに示す。
    /// </remarks>
    public required bool TransactionalDdl { get; init; }

    /// <summary>この方言の識別子（テーブル名・列名・制約名）の長さの上限</summary>
    /// <remarks>
    /// 各方言の識別子クラスの <c>Limit</c>（値の正本は Model の <see cref="IdentifierLengthLimits"/>）を指す。
    /// 5 方言のプロバイダーがそれぞれの値を宣言していることは
    /// <c>IdentifierLengthLimitDeclarationTests</c> が固定する。
    /// </remarks>
    public required IdentifierLengthLimit IdentifierLengthLimit { get; init; }

    /// <summary>上限を超える識別子を断らずに黙って切り詰める方言か（PostgreSQL）</summary>
    /// <remarks>
    /// DB の事実の宣言で、差分と同期の計画は読まない（QuickER は既定名を上限に収め、利用者が付けた名前は入口で断るので、
    /// 切り詰められる名前を DB へ送らない）。docs の識別子の上限の表（<c>identifier-length-limits</c>）の列と、
    /// 名前の DDL の往復の総当たりの因子が読む。
    /// </remarks>
    public required bool TruncatesLongIdentifiers { get; init; }

    /// <summary>
    /// 宣言の型（引数）の単一列の主キーへ入れた NULL を、DB が断らずに採番の値へ置き換えるか（SQLite の rowid の別名＝宣言の型が
    /// 大文字小文字を問わずちょうど <c>INTEGER</c>。ほかの方言は常に偽）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 真になる列は NOT NULL を宣言しても NULL を断らないので、再構築でこの列へ別の列の値を写すと、NULL が黙って採番の値に変わる。
    /// 計画は列の値を見ないので、再構築の合成がその列を印し（<see cref="TableRebuildPlan.RowidAliasNullGuardColumn"/>）、
    /// 同期スクリプトが移送の前に NULL を断る（ほかの方言の NOT NULL 化と同じく失敗して巻き戻る）。
    /// </para>
    /// <para>
    /// 取込が主キーの列を NOT NULL へ補正して告げるか（<see cref="SchemaImportWarningKind.PrimaryKeyNullabilityAdjusted"/>）も
    /// 同じ規則で決める（真になる列は NULL を持てないので告げない）。
    /// </para>
    /// </remarks>
    public required Func<string, bool> SingleColumnPrimaryKeyReplacesNull { get; init; }

    /// <summary>2 つの型表記が、この方言の DB で同じ宣言として保存されるか</summary>
    /// <remarks>
    /// 両側を <see cref="NormalizeTypeNotation"/> に通したうえで <see cref="DbTypeText.AreEquivalent"/>
    /// （前後空白・大文字小文字を無視）で比べる。同期の <c>ALTER COLUMN</c> 判定と、外部キーの両端の型照合が使う。
    /// </remarks>
    public bool AreSameType(string? left, string? right) =>
        DbTypeText.AreEquivalent(
            NormalizeTypeNotation(left ?? string.Empty),
            NormalizeTypeNotation(right ?? string.Empty)
        );

    /// <summary>2 つの型表記が、この方言で外部キーの両端に並べられるか（同期後の外部キーの型の照合に使う）</summary>
    /// <remarks>
    /// <see cref="AreSameType"/> で同じ型なら並べられる。<see cref="ForeignKeyAllowsStringLengthDifference"/> が
    /// <c>true</c> の方言では、同じ文字列型で長さだけが違う型（<c>varchar(50)</c> と <c>varchar(100)</c>。括弧の後ろの
    /// 文字集合などの指定は同じであること）も並べられる。対象の型は <c>char</c> / <c>varchar</c> / <c>nchar</c> /
    /// <c>nvarchar</c> / <c>binary</c> / <c>varbinary</c> / <c>varchar2</c> / <c>nvarchar2</c> / <c>raw</c> で、
    /// Oracle の長さの単位語（<c>CHAR</c> / <c>BYTE</c>）は両端で同じであること（単位語の無い表記と、ある表記は別とみなす）。
    /// <see cref="ForeignKeyAllowsIntegerWidthDifference"/> が <c>true</c> の方言では、幅だけが違う整数型
    /// （<see cref="DiffersOnlyInIntegerWidth"/>）も並べられる。
    /// </remarks>
    public bool AreForeignKeyCompatibleTypes(string? left, string? right)
    {
        if (AreSameType(left, right))
        {
            return true;
        }

        var normalizedLeft = NormalizeTypeNotation(left ?? string.Empty);
        var normalizedRight = NormalizeTypeNotation(right ?? string.Empty);

        return ForeignKeyAllowsStringLengthDifference
                && DiffersOnlyInStringLength(normalizedLeft, normalizedRight)
            || ForeignKeyAllowsIntegerWidthDifference
                && DiffersOnlyInIntegerWidth(normalizedLeft, normalizedRight);
    }

    /// <summary>外部キーを張ったまま片方の端の列を変える文で、両端の型の組（子の型・親の型）を DB が受けるかの答え</summary>
    /// <remarks>
    /// <see cref="AreForeignKeyCompatibleTypes"/> が並べられるとする組は <see cref="ForeignKeyTypeVerdict.Accepts"/>。並べられないとする組は、両側を
    /// <see cref="NormalizeTypeNotation"/> に通して <see cref="IncompatibleForeignKeyTypeVerdict"/> で決める。
    /// </remarks>
    public ForeignKeyTypeVerdict ForeignKeyTypeVerdictOf(string? childType, string? parentType) =>
        AreForeignKeyCompatibleTypes(childType, parentType)
            ? ForeignKeyTypeVerdict.Accepts
            : IncompatibleForeignKeyTypeVerdict(
                NormalizeTypeNotation(childType ?? string.Empty),
                NormalizeTypeNotation(parentType ?? string.Empty)
            );

    /// <summary>外部キーを足す文で、両端の型の組（子の型・親の型）を DB が受けるかの答え</summary>
    /// <remarks>
    /// 同じ型の組（<see cref="AreSameType"/>）は <see cref="ForeignKeyAdditionVerdict.Accepts"/>。違う型の組は、両側を
    /// <see cref="NormalizeTypeNotation"/> に通して <see cref="DifferingForeignKeyTypesOnAddition"/> で決める。
    /// </remarks>
    public ForeignKeyAdditionVerdict ForeignKeyAdditionVerdictOf(
        string? childType,
        string? parentType
    ) =>
        AreSameType(childType, parentType)
            ? ForeignKeyAdditionVerdict.Accepts
            : DifferingForeignKeyTypesOnAddition(
                NormalizeTypeNotation(childType ?? string.Empty),
                NormalizeTypeNotation(parentType ?? string.Empty)
            );

    /// <summary>
    /// 外した外部キーを、両端の型の組（子の型・親の型）で必ず付け直せるか（足す文が受けると測った組で、行のある表でも断られないもの）
    /// </summary>
    /// <remarks>
    /// 測っていない組と、行があると断られることがある組は付け直せないとみなす（保守側）。付け直せるとみなすと、DDL を暗黙にコミットする方言で、
    /// 付け直しが断られたときに外部キーが消えたまま残る。
    /// </remarks>
    public bool CanReaddForeignKeyTypes(string? childType, string? parentType) =>
        ForeignKeyAdditionVerdictOf(childType, parentType)
            is ForeignKeyAdditionVerdict.Accepts
                or ForeignKeyAdditionVerdict.RefusesLaterRows;

    /// <summary>2 つの型表記が、どちらも整数型か（幅が同じでも真）</summary>
    /// <remarks>
    /// 整数型は <c>smallint</c> / <c>int</c> / <c>integer</c> / <c>bigint</c> / <c>int2</c> / <c>int4</c> / <c>int8</c> と、小数部の無い
    /// <c>NUMBER(p)</c> / <c>NUMBER(p,0)</c> / <c>NUMBER(*,0)</c>（Oracle が <c>INTEGER</c> を保存する形）。表記の正規化はしないので、
    /// 方言の正規化が要る比較では呼び出し側が先に通す。
    /// </remarks>
    public static bool DiffersOnlyInIntegerWidth(string? left, string? right) =>
        IntegerTypePattern().IsMatch(left ?? string.Empty)
        && IntegerTypePattern().IsMatch(right ?? string.Empty);

    /// <summary>整数型の表記（幅の違いだけを許す型）</summary>
    [GeneratedRegex(
        @"^\s*(?:smallint|int|integer|bigint|int2|int4|int8|number\s*\(\s*(?:[0-9]+\s*(?:,\s*0\s*)?|\*\s*,\s*0\s*)\))\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    )]
    private static partial Regex IntegerTypePattern();

    /// <summary>2 つの型表記が、同じ文字列型で長さだけが違うか（長さが同じでも真）</summary>
    /// <remarks>
    /// 対象の型と単位語の条件は <see cref="AreForeignKeyCompatibleTypes"/> と同じ。表記の正規化はしないので、
    /// 方言の正規化が要る比較では呼び出し側が先に通す。外部キーの両端の長さの違いを DDL の注記で名指しするのにも使う
    /// （<see cref="ForeignKeyStatementNotes"/>）。
    /// </remarks>
    public static bool DiffersOnlyInStringLength(string? left, string? right)
    {
        var l = StringTypePattern().Match(left ?? string.Empty);
        var r = StringTypePattern().Match(right ?? string.Empty);

        return l.Success
            && r.Success
            && string.Equals(
                l.Groups["base"].Value,
                r.Groups["base"].Value,
                StringComparison.OrdinalIgnoreCase
            )
            && string.Equals(
                l.Groups["unit"].Value,
                r.Groups["unit"].Value,
                StringComparison.OrdinalIgnoreCase
            )
            && string.Equals(
                l.Groups["rest"].Value.Trim(),
                r.Groups["rest"].Value.Trim(),
                StringComparison.OrdinalIgnoreCase
            );
    }

    /// <summary>長さを持つ文字列型の表記（基本の型・長さ・Oracle の単位語・括弧の後ろの指定）</summary>
    [GeneratedRegex(
        @"^\s*(?<base>char|varchar|nchar|nvarchar|binary|varbinary|varchar2|nvarchar2|raw)\s*\(\s*[0-9]+\s*(?<unit>char|byte)?\s*\)(?<rest>.*)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline
    )]
    private static partial Regex StringTypePattern();

    /// <summary>列の変更が、列の型の種類（方言の正規化を通した、括弧より前の基本の名前）を変えるか</summary>
    /// <remarks>
    /// 既定値のある列の型の種類の変更の警告（<see cref="SyncPlanWarningKind.DefaultOnColumnTypeKindChange"/>）と、列が空でないと通らない
    /// 変更の判定（<see cref="RequiresEmptyColumn"/>）が共有する。基本の名前どうしは <see cref="AreSameType"/> で比べる。
    /// </remarks>
    public bool ChangesTypeKind(string? oldType, string? newType) =>
        !AreSameType(BaseTypeName(oldType), BaseTypeName(newType));

    /// <summary>列の変更が、この方言では列の値が全部 NULL か行 0 のときだけ通るか（Oracle）</summary>
    /// <remarks>
    /// <see cref="TypeKindChangeRequiresEmptyColumn"/> の方言の型の種類の変更（<see cref="ChangesTypeKind"/>）と、
    /// <see cref="PrecisionDecreaseRequiresEmptyColumn"/> の方言の、数・日時・期間の同じ種類の型どうしの変更のうち、広げると言い切れない
    /// （<see cref="WidensType"/> が偽）もの。計画は列の値を見ないので、
    /// 真の変更の前後で外して付け直す制約を名指しする（<see cref="SyncPlanWarningKind.ConstraintRebuildAroundEmptyColumnChange"/>）。
    /// </remarks>
    public bool RequiresEmptyColumn(string? oldType, string? newType) =>
        NarrowsType(oldType, newType)
        && (
            ChangesTypeKind(oldType, newType)
                ? TypeKindChangeRequiresEmptyColumn
                    && TypeWidening.ShortensString(
                        NormalizeTypeNotation(oldType ?? string.Empty),
                        NormalizeTypeNotation(newType ?? string.Empty)
                    )
                        is not false
                : PrecisionDecreaseRequiresEmptyColumn
                    && NumberOrTimePattern().IsMatch(BaseTypeName(oldType))
        );

    /// <summary>
    /// 列の変更が型を狭めうるか（既存の値が新しい型に入らず DB が断りうる変更）。広げるか同じと証明できる変更だけを偽にする（保守側）
    /// </summary>
    /// <remarks>
    /// 偽にするのは、同じ型（<see cref="AreSameType"/>）と、どの値も入ると方言が言い切る変更（<see cref="WidensType"/>）だけ。
    /// 既存の行で断られうる文の判定（<see cref="SyncPlanWarningKind.ConstraintRebuildAroundRowDependentChange"/>）が使う。
    /// </remarks>
    public bool NarrowsType(string? oldType, string? newType) =>
        !AreSameType(oldType, newType)
        && !WidensType(oldType ?? string.Empty, newType ?? string.Empty);

    /// <summary>
    /// 外部キーを張ったままの列のこの型の変更を、DB が受けるか（<see cref="ForeignKeyColumnWidening"/> の宣言で判定する）
    /// </summary>
    /// <param name="oldType">DB の今の型</param>
    /// <param name="newType">変えた後の型</param>
    /// <param name="oldOctetLength">
    /// DB の今の列の最大バイト数（取込の事実＝<see cref="SchemaImportResult.ColumnByteLengths"/>。無ければ null）
    /// </param>
    /// <remarks>
    /// <para>
    /// 受けると数えるのは、同じ可変長の型（<c>varchar</c> / <c>nvarchar</c> / <c>varbinary</c> / <c>varchar2</c> / <c>nvarchar2</c>）で長さだけを
    /// 伸ばす変更（Oracle の単位語と、括弧の後ろの指定＝文字集合など、が同じ）だけ。<see cref="ForeignKeyColumnWidening.Refused"/> は常に偽、
    /// <see cref="ForeignKeyColumnWidening.Accepted"/> は伸ばす変更なら真。
    /// </para>
    /// <para>
    /// <see cref="ForeignKeyColumnWidening.WithinLengthPrefix"/> は、1 単位あたりのバイト数を「今の最大バイト数 ÷ 今の長さ」で求め、伸ばした後の
    /// バイト数と今のバイト数の長さの頭のバイト数（255 バイト以下は 1 バイト・256 バイト以上は 2 バイト）が同じなら真。最大バイト数の事実が
    /// 無い列（取込を経ない計画）と、割り切れない事実は受けると数えない（保守側＝必ず断られる文に数える）。括弧の後ろの指定を変える変更
    /// （文字集合の変更）も受けると数えない。
    /// </para>
    /// <para>
    /// 使い道は 2 つある。外部キーを張ったまま断られる文の判定と、表の行を写し直さずに済む変更の判定
    /// （<see cref="RevalidatesOnRowCopy"/> の型の列を持つ表）。2 つめに使えるのは
    /// <see cref="ForeignKeyColumnWidening.WithinLengthPrefix"/> の方言だけ＝MySQL は、行を写し直す変更だけを外部キーのせいで断るので、2 つの
    /// 答えが同じになる。<see cref="ForeignKeyColumnWidening.Accepted"/> は「外部キーが邪魔をしない」という答えで、行を写し直すかは言わない。
    /// </para>
    /// </remarks>
    public bool WidensForeignKeyColumnInPlace(
        string? oldType,
        string? newType,
        long? oldOctetLength
    )
    {
        if (ForeignKeyColumnWidening == ForeignKeyColumnWidening.Refused)
        {
            return false;
        }

        var o = TypeWidening
            .StringLengthPattern()
            .Match(NormalizeTypeNotation(oldType ?? string.Empty));
        var n = TypeWidening
            .StringLengthPattern()
            .Match(NormalizeTypeNotation(newType ?? string.Empty));

        if (
            !o.Success
            || !n.Success
            || !IsVariableLength(o.Groups["base"].Value)
            || !string.Equals(
                o.Groups["base"].Value,
                n.Groups["base"].Value,
                StringComparison.OrdinalIgnoreCase
            )
            || !string.Equals(
                o.Groups["unit"].Value,
                n.Groups["unit"].Value,
                StringComparison.OrdinalIgnoreCase
            )
            || !string.Equals(
                o.Groups["rest"].Value.Trim(),
                n.Groups["rest"].Value.Trim(),
                StringComparison.OrdinalIgnoreCase
            )
            || !long.TryParse(
                o.Groups["len"].Value,
                System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture,
                out var oldLength
            )
            || !long.TryParse(
                n.Groups["len"].Value,
                System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture,
                out var newLength
            )
            || newLength <= oldLength
            || oldLength == 0
        )
        {
            return false;
        }

        if (ForeignKeyColumnWidening == ForeignKeyColumnWidening.Accepted)
        {
            return true;
        }

        if (oldOctetLength is not { } oldBytes || oldBytes % oldLength != 0)
        {
            return false;
        }

        var newBytes = newLength * (oldBytes / oldLength);

        return oldBytes <= 255 == newBytes <= 255;

        static bool IsVariableLength(string baseName) =>
            baseName.ToUpperInvariant()
                is "VARCHAR"
                    or "NVARCHAR"
                    or "VARBINARY"
                    or "VARCHAR2"
                    or "NVARCHAR2";
    }

    /// <summary>数・日時・期間の型の、括弧より前の基本の名前</summary>
    [GeneratedRegex(
        @"^\s*(?:number|numeric|decimal|dec|float|timestamp|time|datetimeoffset|datetime2|datetime|interval)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    )]
    private static partial Regex NumberOrTimePattern();

    /// <summary>型表記の、方言の正規化を通した括弧より前の基本の名前</summary>
    private string BaseTypeName(string? type) =>
        NormalizeTypeNotation(type ?? string.Empty).Split('(')[0];

    /// <summary>2 つの制約の名前が、この方言の DB で重なるか（同じ名前で、名前の範囲も同じか）</summary>
    /// <param name="first">制約</param>
    /// <param name="second">もう一方の制約（<paramref name="first"/> とは別の制約）</param>
    /// <remarks>
    /// <para>
    /// 名前の比べ方（<see cref="ConstraintNamesDistinguishCase"/>）・名前の範囲（<see cref="ConstraintNameScope"/>）・スキーマ
    /// （<see cref="InSameSchema"/>）を全部ここで見る。呼び出し側が名前を先に比べると、比べ方が呼び出し側ごとに割れる。範囲ごとの判定は、
    /// DDL の入口と共有する <see cref="ConstraintNameCollisions.Collide"/>。
    /// </para>
    /// </remarks>
    public bool ConstraintNamesCollide(ConstraintNameUse first, ConstraintNameUse second) =>
        ConstraintNameCollisions.Collide(
            ConstraintNameScope,
            ConstraintNamesDistinguishCase,
            InSameSchema,
            first,
            second
        );

    /// <summary>
    /// 2 つの表が同じスキーマにあるか（スキーマの部分は <see cref="SchemaQualifiedName.Split"/>・比べ方は <see cref="SchemaNames"/> の規則）。
    /// 修飾の無い名前は <see cref="UnqualifiedTableSchema"/> のスキーマで、それが <c>null</c> の方言ではどのスキーマとも同じ
    /// </summary>
    private bool InSameSchema(string first, string second)
    {
        var firstSchema =
            SchemaQualifiedName.Split(SchemaNames.ToStoredForm(first)).Schema
            ?? UnqualifiedTableSchema;
        var secondSchema =
            SchemaQualifiedName.Split(SchemaNames.ToStoredForm(second)).Schema
            ?? UnqualifiedTableSchema;

        return firstSchema is null
            || secondSchema is null
            || SchemaNames.AreSame(firstSchema, secondSchema);
    }

    /// <summary>
    /// 図が持つスキーマの名前の外にある DB の表か（図がスキーマの名前を持たなければ常に偽。取込は、そのスキーマの表だけを修飾の無い名前で返す）
    /// </summary>
    /// <param name="liveTableName">DB の取込が返した表の名前</param>
    /// <remarks>
    /// 差分は、この表が図に無くても削除の候補に出さない。図のスキーマの名前を変えると、前のスキーマの表が全部「図に無い表」になるため。
    /// </remarks>
    public bool IsOutsideDiagramSchema(string liveTableName) =>
        _hasDiagramSchema && SchemaQualifiedName.IsQualified(liveTableName);

    /// <summary>修飾の無い表のスキーマが、図のスキーマの名前か（方言の宣言からは立てられない）</summary>
    private bool _hasDiagramSchema;

    /// <summary>修飾の無い表のスキーマを、図のスキーマの名前に差し替えた宣言（指定が無いか、名前を持たない方言なら同じインスタンス）</summary>
    /// <param name="tableSchema">図のスキーマの名前（指定が無ければ <c>null</c>）</param>
    public SyncDialectCapabilities ForTableSchema(string? tableSchema) =>
        tableSchema is null || UnqualifiedTableSchema is null
            ? this
            : this with
            {
                UnqualifiedTableSchema = tableSchema,
                _hasDiagramSchema = true,
            };

    /// <summary>この方言の DB で実際に効く <c>ON DELETE</c> の参照アクション</summary>
    public ForeignKeyReferentialAction EffectiveOnDelete(ForeignKeyReferentialAction action) =>
        action == ForeignKeyReferentialAction.SetDefault && !SupportsSetDefaultAction
            ? ForeignKeyReferentialAction.NoAction
            : action;

    /// <summary>この方言の DB で実際に効く <c>ON UPDATE</c> の参照アクション</summary>
    public ForeignKeyReferentialAction EffectiveOnUpdate(ForeignKeyReferentialAction action) =>
        !SupportsOnUpdateAction
        || action == ForeignKeyReferentialAction.SetDefault && !SupportsSetDefaultAction
            ? ForeignKeyReferentialAction.NoAction
            : action;
}
