namespace QuickER.Model;

/// <summary>データベースにだけある物の種類</summary>
/// <remarks>並びは画面と図のファイルに並べる順（一意のインデックスは <see cref="Index"/> の中で先に並べる）。</remarks>
public enum DatabaseObjectKind
{
    /// <summary>インデックス（主キー・一意制約が使うものを除く）</summary>
    Index,

    /// <summary>トリガー</summary>
    Trigger,

    /// <summary>CHECK 制約</summary>
    CheckConstraint,

    /// <summary>既定値のある列（1 つの表につき 1 件にまとめ、列を並べる）</summary>
    ColumnDefault,

    /// <summary>取込の範囲の外の表から、この表への外部キー</summary>
    InboundForeignKey,

    /// <summary>無効化されていて、図に入らなかった制約（主キー・一意制約・外部キー）</summary>
    DisabledConstraint,
}

/// <summary>データベースにあって、ER 図では表せない物 1 つ（名前と対象の列だけを持つ）</summary>
/// <remarks>
/// <para>
/// トリガーの本文・CHECK とインデックスの式・既定値の値を入れる場所は持たない。中身には業務の決まりや資格情報が書かれていることがあり、
/// 図のファイルは共有されるため。式があることは <see cref="HasExpression"/> の印だけで表す。
/// </para>
/// <para>
/// <see cref="ErDiagram"/>・<see cref="Entity"/> のメンバーにしない。DDL・C# 生成・差分が受け取る型に無いので、どれもこの一覧を読まない。
/// </para>
/// </remarks>
public sealed record DatabaseObject
{
    /// <summary>種類</summary>
    public required DatabaseObjectKind Kind { get; init; }

    /// <summary>名前（DB の綴り。名前を持たない <see cref="DatabaseObjectKind.ColumnDefault"/> は <c>null</c>）</summary>
    public string? Name { get; init; }

    /// <summary>対象の列（DB の綴り。カタログから分からなければ空）</summary>
    public IReadOnlyList<string> Columns { get; init; } = [];

    /// <summary>一意のインデックスか</summary>
    public bool IsUnique { get; init; }

    /// <summary>一部の行だけを対象にするインデックスか（条件の式は持たない）</summary>
    public bool IsPartial { get; init; }

    /// <summary>対象に、列でなく式を含むか</summary>
    public bool HasExpression { get; init; }

    /// <summary>無効になっているか（<see cref="DatabaseObjectKind.DisabledConstraint"/> は種類が無効を表すので付けない）</summary>
    public bool IsDisabled { get; init; }

    /// <summary>外部キーを持つ、取込の範囲の外の表（<c>スキーマ.表</c>。ほかの種類は <c>null</c>）</summary>
    public string? OtherTable { get; init; }

    /// <summary>中身が同じか（列は並びと綴りまで比べる）</summary>
    /// <param name="other">比べる物</param>
    public bool Equals(DatabaseObject? other) =>
        other is not null
        && Kind == other.Kind
        && string.Equals(Name, other.Name, StringComparison.Ordinal)
        && IsUnique == other.IsUnique
        && IsPartial == other.IsPartial
        && HasExpression == other.HasExpression
        && IsDisabled == other.IsDisabled
        && string.Equals(OtherTable, other.OtherTable, StringComparison.Ordinal)
        && Columns.SequenceEqual(other.Columns, StringComparer.Ordinal);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Kind, Name, Columns.Count);
}

/// <summary>1 つの表の、データベースにだけある物の一覧と、読み取った時点</summary>
public sealed class TableDatabaseObjects
{
    /// <summary>読み取った日時（UTC）</summary>
    public required DateTimeOffset ReadAt { get; init; }

    /// <summary>読み取った DBMS の名前</summary>
    public required string Dbms { get; init; }

    /// <summary>
    /// 読み取ったスキーマの名前（図がスキーマの名前を持ち、テーブルの名前にスキーマを書いていないときだけ。ほかは <c>null</c>）
    /// </summary>
    /// <remarks>図のスキーマの名前を変えた後に、一覧が前のスキーマの内容であることを画面に出すための控え。</remarks>
    public string? TableSchema { get; init; }

    /// <summary>物の一覧（並べる順）</summary>
    public required IReadOnlyList<DatabaseObject> Objects { get; init; }

    /// <summary>読み取った日時のほかが同じか</summary>
    /// <param name="left">片方（物の無い表は <c>null</c>）</param>
    /// <param name="right">もう片方（物の無い表は <c>null</c>）</param>
    /// <remarks>取り直しで日時だけが新しくなった図を、未保存にしないための比べ方。</remarks>
    public static bool HasSameContent(TableDatabaseObjects? left, TableDatabaseObjects? right)
    {
        if (left is null || right is null)
        {
            return left is null && right is null;
        }

        return string.Equals(left.Dbms, right.Dbms, StringComparison.Ordinal)
            && string.Equals(left.TableSchema, right.TableSchema, StringComparison.Ordinal)
            && left.Objects.SequenceEqual(right.Objects);
    }
}
