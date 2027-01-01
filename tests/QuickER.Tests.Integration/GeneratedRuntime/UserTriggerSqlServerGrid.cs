using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Tests.GeneratedConcurrencyFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>保存の途中で、ほかの行か自分の行を書く相手</summary>
public enum TriggerGridTarget
{
    /// <summary>文の当たった行を書き換える</summary>
    OwnRewrite,

    /// <summary>文の当たった行を消す（別の表へ移す形も、元の表からは同じに見える）</summary>
    OwnDelete,

    /// <summary>同じ保存が更新する親（子の挿入・更新より前に書く行）</summary>
    ParentUpdated,

    /// <summary>同じ保存が消す親（子の削除より後に書く行）</summary>
    ParentRemoved,

    /// <summary>同じ保存が更新する兄弟（後ろに並ぶ子）</summary>
    SiblingUpdated,

    /// <summary>同じ保存が消す兄弟（後ろに並ぶ子）</summary>
    SiblingRemoved,
}

/// <summary>保存の途中で行を書く書き手</summary>
public enum TriggerGridWriter
{
    /// <summary>表に張った AFTER トリガー</summary>
    Trigger,

    /// <summary>After の Save フックが、受け取った文脈で流す SQL</summary>
    AfterHook,
}

/// <summary>書き込みの入口</summary>
public enum TriggerGridEntry
{
    /// <summary>直接の <c>InsertAsync</c>・<c>UpdateAsync</c></summary>
    Direct,

    /// <summary>グラフ保存</summary>
    Graph,

    /// <summary>一括挿入</summary>
    Bulk,
}

/// <summary>保存の途中で行が書かれる形の 1 組</summary>
/// <param name="Target">書かれる行</param>
/// <param name="Statement">きっかけの文（メモ 10 か、版の列の無い部品 10 に当たる）</param>
/// <param name="Entry">入口</param>
/// <param name="Writer">書き手</param>
/// <param name="Versioned">行バージョンの列を持つ表か（持たない表は、自分の行を書く形だけ）</param>
/// <param name="Upsert"><c>InsertWhenUpdateMissing</c> を付けるか（グラフ保存の更新だけ）</param>
public sealed record TriggerGridCase(
    TriggerGridTarget Target,
    SaveOperation Statement,
    TriggerGridEntry Entry,
    TriggerGridWriter Writer,
    bool Versioned,
    bool Upsert
)
{
    /// <summary>自分の行を書く形か</summary>
    public bool IsOwn => Target is TriggerGridTarget.OwnRewrite or TriggerGridTarget.OwnDelete;

    /// <summary>ケースの名前</summary>
    public string Id =>
        string.Join(
            '-',
            new[]
            {
                Target.ToString(),
                Statement.ToString(),
                Entry.ToString(),
                Writer.ToString(),
                Versioned ? "Versioned" : "Plain",
                Upsert ? "Upsert" : null,
            }.OfType<string>()
        );

    /// <summary>成り立つ組か（成り立たない組は <c>UserTriggerSqlServerGridNotGenerated</c> に宣言する）</summary>
    public bool IsBuilt =>
        // 削除の後には自分の行がもう無い
        !(IsOwn && Statement == SaveOperation.Delete)
        // 1 回の呼び出しに、ほかに書く行があるのはグラフ保存だけ
        && (IsOwn || (Entry == TriggerGridEntry.Graph && Versioned))
        // 親と一緒に消す子には、挿入も更新も流れない
        && (Target != TriggerGridTarget.ParentRemoved || Statement == SaveOperation.Delete)
        && (Entry != TriggerGridEntry.Bulk || (Statement == SaveOperation.Insert && Versioned))
        && (Writer != TriggerGridWriter.AfterHook || Entry == TriggerGridEntry.Graph)
        && (!Upsert || (Statement == SaveOperation.Update && Entry == TriggerGridEntry.Graph));

    /// <summary>流す組</summary>
    public static IReadOnlyList<TriggerGridCase> All { get; } =
    [
        .. from target in Enum.GetValues<TriggerGridTarget>()
        from statement in Enum.GetValues<SaveOperation>()
        from entry in Enum.GetValues<TriggerGridEntry>()
        from writer in Enum.GetValues<TriggerGridWriter>()
        from versioned in new[] { true, false }
        from upsert in new[] { false, true }
        let gridCase = new TriggerGridCase(target, statement, entry, writer, versioned, upsert)
        where gridCase.IsBuilt
        select gridCase,
    ];

    /// <summary>実装先が流す組（一括挿入は、リモートの口に無い）</summary>
    /// <param name="backend">実装先</param>
    public static IEnumerable<TriggerGridCase> For(TriggerGridBackend backend) =>
        All.Where(gridCase =>
            gridCase.Entry != TriggerGridEntry.Bulk
            || backend is TriggerGridBackend.Ado or TriggerGridBackend.EfCore
        );

    /// <summary>既知の失敗の台帳のケースの名前</summary>
    /// <param name="backend">実装先</param>
    /// <param name="gridCase">組</param>
    public static string LedgerId(TriggerGridBackend backend, TriggerGridCase gridCase) =>
        $"{backend}/{gridCase.Id}";
}

/// <summary>保存を囲む外のトランザクション</summary>
public enum OuterTransaction
{
    /// <summary>囲まない</summary>
    None,

    /// <summary>確定する <c>TransactionScope</c></summary>
    Completed,

    /// <summary>確定せずに捨てる <c>TransactionScope</c></summary>
    RolledBack,

    /// <summary>捨てる外の中で、確定する <c>RequiresNew</c> の内側</summary>
    RequiresNew,

    /// <summary>捨てる外の中で、取引から外れる <c>Suppress</c> の内側</summary>
    Suppressed,

    /// <summary>中のコードが動いている間に時間切れになる</summary>
    TimedOut,

    /// <summary>外に加わった内側が、中のコードが動いている間に時間切れになる</summary>
    InnerTimedOut,

    /// <summary>外に加わった内側を、確定せずに閉じる</summary>
    InnerAbandoned,
}

/// <summary>外のトランザクションの中で流す書き込み</summary>
public enum OuterOperation
{
    /// <summary>新しい親と子のグラフ保存</summary>
    Add,

    /// <summary>親と子を更新するグラフ保存</summary>
    Update,

    /// <summary>子だけを消すグラフ保存</summary>
    RemoveChild,

    /// <summary>親を子ごと消すグラフ保存</summary>
    RemoveRoot,

    /// <summary>根が 2 つのグラフ保存</summary>
    SaveMany,

    /// <summary>親を更新し、子を消すグラフ保存</summary>
    UpdateAndRemoveChild,

    /// <summary>直接の <c>InsertAsync</c></summary>
    DirectInsert,

    /// <summary>直接の <c>UpdateAsync</c>（行バージョンの列を持つ表）</summary>
    DirectUpdate,

    /// <summary>直接の <c>UpdateAsync</c>（行バージョンの列を持たない表）</summary>
    UnversionedUpdate,

    /// <summary>直接の <c>DeleteAsync</c></summary>
    DirectDelete,

    /// <summary>一括挿入</summary>
    BulkInsert,

    /// <summary>新しい親と子を保存し、同じ囲みの中で直してもう一度保存する</summary>
    AddThenUpdate,
}

/// <summary>外のトランザクションの 1 組</summary>
/// <param name="Operation">書き込み</param>
/// <param name="Outer">外のトランザクション</param>
public sealed record OuterTransactionCase(OuterOperation Operation, OuterTransaction Outer)
{
    /// <summary>ケースの名前</summary>
    public string Id => $"{Operation}-{Outer}";

    /// <summary>書き込みが DB に残る囲みか</summary>
    public bool IsKept =>
        Outer
            is OuterTransaction.Completed
                or OuterTransaction.RequiresNew
                or OuterTransaction.Suppressed;

    /// <summary>時間切れを待つ囲みか（待つ時間が要るので、フックの無い QuickER 版だけが流す）</summary>
    public bool WaitsForTimeout =>
        Outer is OuterTransaction.TimedOut or OuterTransaction.InnerTimedOut;

    /// <summary>流す組（囲まない形は、ほかの囲みの基準として毎回流す）</summary>
    public static IReadOnlyList<OuterTransactionCase> All { get; } =
    [
        .. from operation in Enum.GetValues<OuterOperation>()
        from outer in Enum.GetValues<OuterTransaction>()
        where outer != OuterTransaction.None
        select new OuterTransactionCase(operation, outer),
    ];

    /// <summary>実装先が流す組</summary>
    /// <param name="backend">実装先</param>
    /// <param name="withHook">Save フックを登録したか</param>
    public static IEnumerable<OuterTransactionCase> For(
        TriggerGridBackend backend,
        bool withHook
    ) =>
        All.Where(outerCase =>
            !outerCase.WaitsForTimeout || (backend == TriggerGridBackend.Ado && !withHook)
        );

    /// <summary>既知の失敗の台帳のケースの名前</summary>
    /// <param name="backend">実装先</param>
    /// <param name="withHook">Save フックを登録したか</param>
    /// <param name="outerCase">組</param>
    public static string LedgerId(
        TriggerGridBackend backend,
        bool withHook,
        OuterTransactionCase outerCase
    ) => $"{backend}{(withHook ? "+hook" : "")}/{outerCase.Id}";
}
