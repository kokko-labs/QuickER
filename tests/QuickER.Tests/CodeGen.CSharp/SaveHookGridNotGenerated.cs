using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>Save フックが行を変える形の総当たり（<see cref="SaveHookGrid"/>・<see cref="SaveHookAddedRows"/>）が作らない形の宣言</summary>
/// <remarks>純粋なデータ（Engines の型と BCL だけを参照する）。</remarks>
internal static class SaveHookGridNotGenerated
{
    /// <summary>宣言</summary>
    public static NotGeneratedDeclaration Declaration { get; } =
        new(
            "SaveHookGrid",
            [
                ProtectionNames.EnginePart(EngineIds.GeneratedRuntime, "SaveHookMoves"),
                ProtectionNames.EnginePart(EngineIds.GeneratedRuntime, "SaveHookAddedRows"),
                ProtectionNames.EnginePart(EngineIds.GeneratedRuntime, "SaveHookUnmarks"),
            ],
            [
                NotGenerated.Accepted(
                    "skipping-hook",
                    "グラフに初めからある行の操作をスキップするフック",
                    "飛ばした操作は行を変えない。スキップの意味論は決まった形の行と実装先の一致が受け持つ。"
                        + "フックの足した行を飛ばす形は足した行の総当たりが、印を外した行を飛ばす形は印を外す総当たりが作る",
                    "`SaveHookAdoSqliteRuntimeTests`・`GeneratedRuntime/SaveHookAddedRows`・`GeneratedRuntime/SaveHookUnmarks`"
                ),
                NotGenerated.Accepted(
                    "remote-in-memory-backend",
                    "サーバーがインメモリで保存するリモートで、印・キー・値を変える手を流す形",
                    "リモートの応答の組み立てはサーバーの Repository に依らず同じで、手ごとの答えは Remote と InMemory の両方が流す。"
                        + "サーバーの答えそのものが割れる形（足した行を飛ばす・例外）は、足した行の総当たりがこの実装先でも流す",
                    "`GeneratedRuntime/SaveHookAddedRows`"
                ),
                NotGenerated.Accepted(
                    "foreign-key-seen-by-before",
                    "子の Before が見る、親のキーで埋まった外部キーの値を比べる形",
                    "網は保存の後の行だけを比べる。EF Core は埋めなくても自分で外部キーを補うので、保存の後の行には差が出ない",
                    "`BackendParityRuntimeTests`（行 `n2-hook-assigned-keys-reach-new-children`）"
                ),
                NotGenerated.Accepted(
                    "session-writes",
                    "After が、受け取った文脈（ISaveHookContext）で SQL やバイナリ列を書く形",
                    "保存と同じトランザクションで DB へ直に書く口で、グラフの行を変えない",
                    "`SaveHookAdoSqliteRuntimeTests`・`SaveHookAdoSqliteBinaryWriteRuntimeTests`"
                ),
                NotGenerated.Accepted(
                    "refused-before-hooks",
                    "Before より前の検査が断るグラフ（値を変えた行と、同じ主キーの新しい行を一緒に持つ形・消す子を配列で持つ形）",
                    "docs のグラフ保存の節が断ると決めた形で、フックは呼ばれない",
                    "`GraphSaveOperationsTests`"
                ),
                NotGenerated.Accepted(
                    "value-not-free-yet",
                    "フックの付けた削除の印が次の保存まで残る行の、値か主キーを取る新しい行",
                    "最初の保存では行がまだ値を持っているので、どの実装でも一意制約が断る",
                    NotGenerated.Unguarded
                ),
                NotGenerated.Accepted(
                    "remove-from-collection",
                    "コレクションから行を外すだけのフック",
                    "外した行は保存に入らず、消すには削除の印が要る（docs の行の削除の節）",
                    NotGenerated.Unguarded
                ),
                NotGenerated.Accepted(
                    "child-refers-to-its-parent",
                    "グラフの子が、親への参照も持つ形",
                    "書く順は外部キーの列から決める。参照も読むのは EF Core だけで、答えが変わるのは、消す行の主キーを新しい親が取る形だけになる。その形は置き換えの総当たりが、参照の有無の両方で作る",
                    "`GraphSaveReplacedKeyTests`"
                ),
                NotGenerated.Accepted(
                    "three-levels",
                    "孫の行を変えるフック",
                    "親と子の間の前後と同じ規則が段ごとに当たる。段の深さが効く書く順は、書く順の総当たりが 3 段と 4 段で作る",
                    "`GeneratedRuntime/GraphSaveOrder`"
                ),
                NotGenerated.Accepted(
                    "sql-server-backend",
                    "SQL Server の Repository で保存する組",
                    "QuickER 版の SQL Server は SQLite と同じ保存の部品を通る。時点・手・操作・先の印ごとの 1 組を、SQLite と答えを比べて流す",
                    "`SaveHookSqlServerGridRuntimeTests`"
                ),
            ]
        )
        {
            Matrix = NotGeneratedMatrix.Outside(
                "手書きの 2 つの型を使い、行列の担当のセルを持つ生成フィクスチャへは流さない"
            ),
            NoAreaReason =
                "保存の途中でフックが行を変える手順の総当たりで、台帳の領域の軸（実装先・関係の形）で答える形でない",
        };
}
