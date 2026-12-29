using System.Text.Json.Serialization;
using QuickER.Model;

namespace QuickER.Documents;

/// <summary>
/// ER 図の保存単位。意味モデル（<see cref="Schema"/>）と視覚情報（<see cref="Layout"/>）を分離して保持する
/// </summary>
/// <remarks>
/// 保存 JSON は <c>{ version, schema, layout }</c> 形式。<see cref="Schema"/> は CLI・生成器・
/// エクスポータが消費する意味モデルそのもので、<see cref="Layout"/> はアプリのキャンバス表示専用。
/// <see cref="Layout"/> を <c>null</c> にすると配置情報を持たない「スキーマのみ文書」（エクスポート用）となり、
/// 直列化設定（WhenWritingNull）により layout キー自体が JSON へ出力されない。読み込み側は layout の
/// 欠落・空を検知して全体を自動整列するため、この形式のファイルもそのまま開ける（可逆）。
/// </remarks>
public sealed class DiagramDocument
{
    /// <summary>読める保存フォーマットの最新のバージョン（初回リリースを 1 とする）</summary>
    /// <remarks>
    /// 書くバージョンは図の中身で決まる（<see cref="WithWrittenVersion"/>）。2 は、図のスキーマの名前（<see cref="ErDiagram.TableSchema"/>）を
    /// 持つ図だけが使う。
    /// </remarks>
    public const int CurrentVersion = 2;

    /// <summary>保存フォーマットのバージョン（ファイルから読んだ値。書く値は <see cref="WithWrittenVersion"/> が決める）</summary>
    public int Version { get; set; } = CurrentVersion;

    /// <summary>このバージョンが対応するより新しいフォーマットで保存された文書かどうか</summary>
    /// <remarks>
    /// 未知のプロパティはデシリアライズで黙って無視されるため、新しいフォーマットの文書を
    /// そのまま読み書きすると未対応のデータが静かに失われる。読み込み側はこのフラグを見て
    /// ユーザーへ警告すること（GUI は続行確認、CLI は標準エラーへの警告出力）。
    /// </remarks>
    [JsonIgnore]
    public bool IsNewerFormat => Version > CurrentVersion;

    /// <summary>意味モデル（エンティティ・リレーション）</summary>
    public ErDiagram Schema { get; set; } = new();

    /// <summary>エンティティ ID → レイアウト（視覚情報）のサイドカー</summary>
    /// <remarks>
    /// <c>null</c> はスキーマのみ文書（エクスポート用）を表し、直列化設定（WhenWritingNull）により
    /// layout キー自体が JSON へ出力されない。初期化子（<c>new()</c>）は維持するため、layout キーを
    /// 欠いた JSON をデシリアライズしても非 null（空辞書）になる（＝null になるのは明示代入時のみ）。
    /// </remarks>
    public Dictionary<Guid, EntityLayout>? Layout { get; set; } = new();

    /// <summary>エンティティ ID → データベースにだけある物の一覧（DB から取り込んだテーブルの分だけ）</summary>
    /// <remarks>
    /// <para>
    /// 取り込んだ時点の控えで、プロパティパネルの表示だけが読む。<see cref="Schema"/> の外に置くので、DDL・C# 生成・同期の差分は読まない。
    /// 欠けても取り込み直せば戻るので、足しても <see cref="CurrentVersion"/> は変わらない。
    /// </para>
    /// <para>
    /// 書き出すのは <see cref="Schema"/> に在るテーブルの分だけで、1 つも無ければキーを書かない（<see cref="JsonStorageService"/> が絞る）。
    /// 読込は、図に無いテーブルの分を断らない。
    /// </para>
    /// </remarks>
    public Dictionary<Guid, TableDatabaseObjects>? DatabaseObjects { get; set; }

    /// <summary>ファイルへ書くバージョンを入れた写し（元の文書は変えない。中身は共有する）</summary>
    /// <remarks>
    /// <para>
    /// 図のスキーマの名前を知らない版の QuickER は、値を黙って読み捨てて既定のスキーマの表を変えるので、値のある図だけを 2 で書いて
    /// 気付かせる。値の無い図は 1 で書き、古い版でも確認なしに開ける。
    /// </para>
    /// <para>この版より新しいバージョンの文書は、知らない中身を持つ印を消さないように番号を下げない。</para>
    /// </remarks>
    internal DiagramDocument WithWrittenVersion()
    {
        var written = (DiagramDocument)MemberwiseClone();

        if (!IsNewerFormat)
        {
            written.Version = Schema?.TableSchema is null ? 1 : 2;
        }

        return written;
    }
}
