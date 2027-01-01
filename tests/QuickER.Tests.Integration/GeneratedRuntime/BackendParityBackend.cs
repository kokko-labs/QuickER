using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using QuickER.Provider.Sqlite;
using QuickER.Tests.GeneratedBackendParityFixture;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.ValuePools;
using EfOnly = QuickER.Tests.GeneratedBackendParityEfCoreOnlyFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>一致テストで比べる実装先</summary>
public enum ParityBackendKind
{
    /// <summary>QuickER 版 Repository（SQLite 実ファイル）＝ほかの実装先の基準</summary>
    Ado,

    /// <summary>EF Core（SQLite 実ファイル）</summary>
    EfCore,

    /// <summary>インメモリ Repository</summary>
    InMemory,

    /// <summary>リモート（in-process Kestrel・サーバー側の実体は QuickER 版 Repository の SQLite 実ファイル）</summary>
    Remote,

    /// <summary>
    /// リモート（in-process Kestrel・サーバー側は EF Core 単独で生成した構成＝BackendParityEfCoreOnlyFixture のエンドポイントと
    /// EF Core 版 Repository の SQLite 実ファイル。クライアントは実装先一致フィクスチャの HTTP クライアント）
    /// </summary>
    RemoteEfCoreOnly,
}

/// <summary>実装先の性質</summary>
public static class ParityBackendKinds
{
    /// <summary>HTTP クライアント越しの実装先か（リモート面しか持たない）</summary>
    public static bool IsRemote(ParityBackendKind kind) =>
        kind is ParityBackendKind.Remote or ParityBackendKind.RemoteEfCoreOnly;

    /// <summary>除外 blob の Stream アクセサが動く実装先か（EF Core の実装先は NotSupported＝docs に書いてある違い）</summary>
    public static bool HasBlobStream(ParityBackendKind kind) =>
        kind is not (ParityBackendKind.EfCore or ParityBackendKind.RemoteEfCoreOnly);
}

/// <summary>シナリオが実装先の組み立てに求める条件</summary>
/// <param name="WithHooks">記録するだけの Save フックを登録するか（EF Core では保存の経路そのものが変わる）</param>
/// <param name="DisableEfCoreSavepoints">EF Core のトランザクションで自動セーブポイントを切るか（MARS と同じ状態を SQLite で作る）</param>
/// <param name="SkipBefore">Before フックが false を返して飛ばす呼び出し（<c>Delete:order_lines/100</c> の形）</param>
/// <param name="HookRules">Save フックの振る舞いの規則（<see cref="ParityHookRule"/>。先に当たった規則だけが効く）</param>
/// <param name="RetryEfCoreFirstCommit">
/// EF Core に再試行する実行戦略を設定し、DbContext ごとに最初のコミットを一時的な失敗にするか（グラフ保存を 2 回目の試行で
/// 成立させる＝試行をまたいで持ち越すものを見る）
/// </param>
/// <param name="CaseInsensitiveCustomerCode">
/// 保存先の <c>customers.code</c> を <c>COLLATE NOCASE</c> で作るか（参照する外部キー <c>contacts.customer_code</c> に、大文字小文字だけが
/// 違う綴りを保存できる。SQL Server の既定の照合順序と同じ状態を SQLite で作る）
/// </param>
public sealed record ParityBackendOptions(
    bool WithHooks = true,
    bool DisableEfCoreSavepoints = false,
    IReadOnlyList<string>? SkipBefore = null,
    IReadOnlyList<ParityHookRule>? HookRules = null,
    bool RetryEfCoreFirstCommit = false,
    bool CaseInsensitiveCustomerCode = false
);

/// <summary>Save フックの振る舞い</summary>
public enum ParityHookBehavior
{
    /// <summary>記録だけして続ける（規則の無い呼び出しと同じ）</summary>
    Record,

    /// <summary>Before が false を返してその行を飛ばす</summary>
    Skip,

    /// <summary>Before が行の値を書き換えてから false を返して飛ばす（H3）</summary>
    EditThenSkip,

    /// <summary>Before が行の値を書き換えて続ける（監査列を埋めるような使い方）</summary>
    EditThenContinue,

    /// <summary>Before が例外を投げる（保存の前に失敗する）</summary>
    ThrowBefore,

    /// <summary>After が例外を投げる（行を書いた後に失敗し、保存を巻き戻す）</summary>
    ThrowAfter,

    /// <summary>
    /// Before が、キーの未設定な新しい行のキーを決めて続け、決めた後の行のキーと外部キーを記録する（親の Before がキーを決める形で、
    /// 新しい子の外部キーが子の Before の時点で埋まっていることを hooks-before で比べる。決まった形のシナリオだけが使い、乱数の列は
    /// 作らない）
    /// </summary>
    AssignKey,

    /// <summary>
    /// Before が顧客の code（一意制約を参照する外部キーの親の列＝EF Core の代替キー）を
    /// <see cref="ParityHookRecorder.RewrittenCode"/> へ書き換えて続ける（顧客にだけ当てる。追跡した後で代替キーが変わる形を、
    /// 決まった形のシナリオだけが作る。乱数の列は作らない）
    /// </summary>
    EditKeyThenContinue,

    /// <summary>
    /// After が context で注文の除外 blob を書いて続ける（payload は <c>WriteBinaryColumnAsync</c> の Stream で
    /// <see cref="ParityHookRecorder.HookPayload"/> を、thumb はファイル糖衣の <c>WriteBinaryColumnFromFileAsync</c> で
    /// <see cref="ParityHookRecorder.HookThumb"/> を書く。注文にだけ当てる。EF Core の context は NotSupported＝docs に書いてある違い。
    /// 決まった形のシナリオだけが使い、乱数の列は作らない）
    /// </summary>
    AfterWriteBlob,

    /// <summary>
    /// After が context の <c>WriteBinaryColumnAsync</c> で、注文の除外していない列（<see cref="ParityHookRecorder.NonExcludedColumn"/>）へ
    /// <see cref="ParityHookRecorder.HookPayload"/> を書こうとする（注文にだけ当てる。書けるのは除外した無制限バイナリ列だけ＝
    /// QuickER 版とインメモリは断る。決まった形のシナリオだけが使い、乱数の列は作らない）
    /// </summary>
    AfterWriteNonExcludedColumn,

    /// <summary>
    /// After が context の <c>WriteBinaryColumnAsync</c> で、注文に無いプロパティ名（<see cref="ParityHookRecorder.UnknownColumn"/>）へ
    /// 書こうとする（注文にだけ当てる。決まった形のシナリオだけが使い、乱数の列は作らない）
    /// </summary>
    AfterWriteUnknownColumn,

    /// <summary>
    /// After が context の <c>ExecuteSqlAsync</c> で <see cref="ParityHookRecorder.AuditSql"/>（顧客 2 の note を書く＝保存した行と別の
    /// 表の行）を流して続ける（注文にだけ当てる。インメモリの context は NotSupported＝docs に書いてある違い。決まった形のシナリオ
    /// だけが使い、乱数の列は作らない）
    /// </summary>
    AfterExecuteSql,

    /// <summary>
    /// Before が注文の除外 blob（payload を <see cref="ParityHookRecorder.HookPayload"/>・thumb を
    /// <see cref="ParityHookRecorder.HookThumb"/>）をエンティティに書いて続ける（注文にだけ当てる。挿入では、リモートの
    /// 保存の応答が除外列を運ばず、サーバーのフックが書いた blob がクライアントのエンティティへ戻らないこと、更新では、除外列を書ける
    /// 実装先が書き、書けない実装先が断ることを見る。決まった形のシナリオだけが使い、乱数の列は作らない）
    /// </summary>
    EditBlobsThenContinue,

    /// <summary>
    /// Before が注文の除外 blob を未取得の形（payload は null・thumb は空）へ戻して続ける（注文にだけ当てる。決まった形のシナリオだけが
    /// 使い、乱数の列は作らない）
    /// </summary>
    UnsetBlobsThenContinue,

    /// <summary>
    /// Before が、同じ保存の中で見えた別の行（<see cref="ParityHookRule.Row"/>。自分でもよい）の値を書き換えて更新の印を付け、続ける
    /// （決まった形のシナリオだけが使い、乱数の列は作らない）
    /// </summary>
    EditRowThenContinue,

    /// <summary>
    /// Before が、同じ保存の中で見えた別の行（<see cref="ParityHookRule.Row"/>）に削除の印を付けて続ける（決まった形のシナリオだけが使い、
    /// 乱数の列は作らない）
    /// </summary>
    RemoveRowThenContinue,

    /// <summary>
    /// Before が、同じ保存の中で見えた別の行（<see cref="ParityHookRule.Row"/>）の削除の印を更新の印へ戻して続ける（決まった形のシナリオだけが
    /// 使い、乱数の列は作らない）
    /// </summary>
    KeepRowThenContinue,

    /// <summary>
    /// Before が、同じ保存の中で見えた注文（<see cref="ParityHookRule.Row"/>）に、保存先にある明細
    /// （<see cref="ParityHookRowValues.StoredLineKey"/>）を削除の印つきで足して続ける（決まった形のシナリオだけが使い、乱数の列は作らない）
    /// </summary>
    AddRemovedLineThenContinue,

    /// <summary>
    /// Before が、同じ保存の中で見えた注文（<see cref="ParityHookRule.Row"/>）のコレクションから明細を全部外して続ける（印は付けない。決まった形の
    /// シナリオだけが使い、乱数の列は作らない）
    /// </summary>
    TakeLinesOutThenContinue,

    /// <summary>
    /// Before が、同じ保存の中で見えた顧客（<see cref="ParityHookRule.Row"/>）の、削除の印の注文の明細を、印の無い最初の注文へ外部キーごと
    /// 移して続ける（決まった形のシナリオだけが使い、乱数の列は作らない）
    /// </summary>
    MoveLinesThenContinue,

    /// <summary>
    /// After が、同じ保存の中で見えた行（<see cref="ParityHookRule.Row"/>。自分でもよい）の値を書き換えて更新の印を付ける（決まった形の
    /// シナリオだけが使い、乱数の列は作らない）
    /// </summary>
    AfterEditRow,

    /// <summary>
    /// After が、同じ保存の中で見えた行（<see cref="ParityHookRule.Row"/>）の主キーを書き換える（決まった形のシナリオだけが使い、乱数の列は
    /// 作らない）
    /// </summary>
    AfterChangeRowKey,

    /// <summary>
    /// After が context の <c>ExecuteSqlAsync</c> で同じ保存の中で見えた注文（<see cref="ParityHookRule.Row"/>）の行を消してから、その
    /// エンティティの値を書き換える（注文にだけ当てる。インメモリの context は NotSupported。決まった形のシナリオだけが使い、乱数の列は
    /// 作らない）
    /// </summary>
    AfterDeleteRowThenEdit,

    /// <summary>
    /// After が、同じ保存の中で見えた行（<see cref="ParityHookRule.Row"/>）に新しい子を足す（注文なら明細、顧客なら 顧客コードの連絡先。
    /// 決まった形のシナリオだけが使い、乱数の列は作らない）
    /// </summary>
    AfterAddLine,

    /// <summary>
    /// After が、同じ保存の中で見えた注文（<see cref="ParityHookRule.Row"/>）のコレクションから明細を全部外す（印は付けない。決まった形の
    /// シナリオだけが使い、乱数の列は作らない）
    /// </summary>
    AfterTakeLinesOut,

    /// <summary>
    /// After が、同じ保存の中で見えた注文（<see cref="ParityHookRule.Row"/>）の明細のコレクションを、空の新しいコレクションへ差し替える
    /// （決まった形のシナリオだけが使い、乱数の列は作らない）
    /// </summary>
    AfterReplaceLines,

    /// <summary>
    /// After が、同じ保存の中で見えた注文（<see cref="ParityHookRule.Row"/>）の明細を逆の順に並べ替え、先頭の明細をもう 1 度足す（決まった形の
    /// シナリオだけが使い、乱数の列は作らない）
    /// </summary>
    AfterReorderLines,
}

/// <summary>
/// Save フックの振る舞いの規則。<paramref name="Target"/> は呼び出し（<c>Update:customers/1</c>）か、表の全行（<c>Update:customers</c>）
/// </summary>
/// <param name="Target">呼び出しか表</param>
/// <param name="Behavior">振る舞い</param>
/// <param name="Reason">
/// 飛ばすときにフックが返す理由（<see cref="ParityHookBehavior.Skip"/>・<see cref="ParityHookBehavior.EditThenSkip"/> だけが使う。
/// null は理由なし）
/// </param>
/// <param name="FirstCallOnly">
/// Before の規則を、1 回の保存の中でその呼び出しに初めて当たったときだけ当て、2 回目からは記録だけして続けるか（EF Core の実行戦略の
/// やり直しの試行で答えが変わる形。決まった形のシナリオだけが使い、乱数の列は作らない）
/// </param>
public sealed record ParityHookRule(
    string Target,
    ParityHookBehavior Behavior,
    string? Reason = null,
    bool FirstCallOnly = false
)
{
    /// <summary>
    /// 書き換える先の行のキー（<c>orders/10</c> の形。<see cref="ParityHookBehavior.EditRowThenContinue"/>・
    /// <see cref="ParityHookBehavior.RemoveRowThenContinue"/>・<see cref="ParityHookBehavior.AfterEditRow"/>・
    /// <see cref="ParityHookBehavior.AfterChangeRowKey"/>・<see cref="ParityHookBehavior.AfterDeleteRowThenEdit"/> だけが使う）
    /// </summary>
    /// <remarks>公開のプロパティにしないのは、種の指紋の要約（公開のプロパティを名前の順に書く）を変えないため。</remarks>
    internal string? Row { get; init; }

    /// <summary>規則が呼び出し（<c>操作:表/キー</c>）に当たるか</summary>
    public bool Matches(string call) =>
        call == Target || call.StartsWith(Target + "/", StringComparison.Ordinal);
}

/// <summary>Before が飛ばすときに返す理由の水準（決まった形のシナリオと乱数の生成器が共有する）</summary>
internal static class ParitySkipReasons
{
    /// <summary>
    /// 水準の名前と値（null は理由なし）。空・空白・全角の空白・非 ASCII・改行・サロゲートペアは、結果の <c>Reason</c> が加工されずに
    /// 届くこと（リモートは JSON で運ぶ）を見る
    /// </summary>
    /// <remarks>
    /// 静的なフィールドでなくプロパティにするのは、シナリオの一覧の初期化が別のファイルの静的なフィールドより先に走りうるため（partial の
    /// 静的な初期化の順はファイルをまたいで決まらない）。
    /// </remarks>
    public static (string Name, string? Value)[] All =>
        [
            ("none", null),
            ("empty", ""),
            ("blank", " "),
            ("ideographic-space", TextEdges.IdeographicSpace),
            ("non-ascii", TextEdges.KanjiNihon),
            ("line-break", "first\nsecond"),
            ("surrogate-pair", TextEdges.GrinningFace),
        ];
}

/// <summary>Save フックの <see cref="ParityHookBehavior.ThrowBefore"/>・<see cref="ParityHookBehavior.ThrowAfter"/> が投げる例外</summary>
public sealed class ParityHookException(string message) : Exception(message);

/// <summary>
/// 一致テストの 1 つの実装先。操作が使うリポジトリ（リモート面と、あれば全機能面）・同じ保存先を Save フックなしで触る
/// 「ほかの書き手」・フックの記録・読み込んだグラフの置き場（スロット）を持つ
/// </summary>
/// <remarks>
/// <para>
/// 「ほかの書き手」は、テストの種まきと、別の利用者の書き込み（行の削除・更新）を作るのに使う。SQLite を保存先にする
/// 実装先（QuickER 版・EF Core・リモート）は同じファイルへの QuickER 版 Repository、インメモリは同じストアへの
/// インメモリ Repository で、どちらも Save フックを登録しない。
/// </para>
/// <para>
/// 保存先の状態もこの書き手で読む（<see cref="ReadStateAsync"/>）。SQLite の生の値（decimal・日時の TEXT の書式）は
/// 書いた実装先によって表記が違い得るので、型に戻してから比べる。型に戻せない値を書いた実装先は、読み取りの例外として
/// 違いに現れる。
/// </para>
/// </remarks>
public sealed class ParityBackend : IAsyncDisposable
{
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;
    private readonly IDisposable? _storage;
    private readonly InProcessRemoteServer? _server;
    private readonly OpenApiWireCheck? _wire;
    private readonly HttpClient? _wireClient;
    private readonly ParityWaitingHandler? _waiting;

    private ParityBackend(
        ParityBackendKind kind,
        ServiceProvider provider,
        ParityRepositories outside,
        List<string> hooks,
        IDisposable? storage,
        InProcessRemoteServer? server,
        OpenApiWireCheck? wire = null,
        HttpClient? wireClient = null,
        ParityWaitingHandler? waiting = null
    )
    {
        Kind = kind;
        _provider = provider;
        _scope = provider.CreateScope();
        Outside = outside;
        Hooks = hooks;
        _storage = storage;
        _server = server;
        _wire = wire;
        _wireClient = wireClient;
        _waiting = waiting;
    }

    /// <summary>実装先の種類</summary>
    public ParityBackendKind Kind { get; }

    /// <summary>Save フックを登録しない、同じ保存先への全機能面のリポジトリ（種まき・ほかの書き手・状態の読み取り）</summary>
    public ParityRepositories Outside { get; }

    /// <summary>Save フックが記録した呼び出し（<c>Before:Delete:order_lines/100</c> の形）</summary>
    public List<string> Hooks { get; }

    /// <summary>直前の保存の結果が報告した、フックが飛ばした操作（流す仕組みが手ごとに空にする）</summary>
    public List<ParitySkip> Skipped { get; } = [];

    /// <summary>直前の保存の結果が報告した、保存が消した行のキー（流す仕組みが手ごとに空にする）</summary>
    /// <remarks>
    /// 並びは決まっていないので、キーの順にそろえる。フックがサーバーのグラフに足した行（<see cref="ParityHookRowValues.StoredLineKey"/>）は、
    /// リモートのクライアントが名指せる実体を持たないので、どの実装先でも除く。
    /// </remarks>
    public List<string> Deleted { get; } = [];

    /// <summary>
    /// 保存を流し、応答を待つ間に変更をする。応答を待たない直結の実装先では、保存の直後にする（どちらも、次の保存から見れば同じ変更になる）
    /// </summary>
    /// <param name="save">保存</param>
    /// <param name="edit">待つ間の変更</param>
    public async Task<string> EditWhileWaitingAsync(Func<Task<string>> save, Action edit)
    {
        if (_waiting is null)
        {
            if (_server is not null)
            {
                throw new InvalidOperationException(
                    $"{Kind} has no {nameof(ParityWaitingHandler)}, so the edit would not run while the save waits."
                );
            }

            var saved = await save();
            edit();

            return saved;
        }

        _waiting.BeforeNextResponse = edit;
        var outcome = await save();

        return _waiting.BeforeNextResponse is null
            ? outcome
            : throw new InvalidOperationException(
                $"{Kind} got no response while the save waited, so the edit did not run."
            );
    }

    /// <summary>保存の結果の飛ばした操作と消した行を記録し、保存した行の数を返す</summary>
    /// <param name="result">保存の結果</param>
    public int Record(SaveResult result)
    {
        Skipped.Clear();
        Skipped.AddRange(ParitySkip.Of(result));
        Deleted.Clear();
        Deleted.AddRange(
            result
                .Deleted.Select(ParityFormat.KeyOf)
                .Where(key => key != $"order_lines/{ParityHookRowValues.StoredLineKey}")
                .Order(StringComparer.Ordinal)
        );

        return result.Count;
    }

    /// <summary>全件必須の保存が断った操作を、飛ばした操作の 1 件として記録する</summary>
    /// <remarks>
    /// 断った操作の Entity が、スロットに置いたグラフ（利用者が保存に渡したインスタンス）の行でなければ、書式の後ろに
    /// <c>:not-in-slots</c> を付ける。リモートのクライアントが位置から引く行を取り違えると、基準と食い違って赤になる。
    /// </remarks>
    /// <param name="rejected">保存が投げた例外</param>
    public void Record(SaveOperationRejectedException rejected)
    {
        var operation = rejected.Rejected!;
        var skip = ParitySkip.Of(operation);
        Skipped.Clear();
        Skipped.Add(
            InSlots(operation.Entity) ? skip : skip with { Text = skip.Text + ":not-in-slots" }
        );
    }

    /// <summary>スロットに置いたグラフのどれかの行か（参照で比べ、カスケードの子を辿る）</summary>
    private bool InSlots(EntityBaseCore entity)
    {
        var pending = new Stack<EntityBaseCore>(Slots.Values);

        while (pending.Count > 0)
        {
            var current = pending.Pop();

            if (ReferenceEquals(current, entity))
            {
                return true;
            }

            foreach (var child in current.EnumerateCascadeChildren())
            {
                pending.Push(child);
            }
        }

        return false;
    }

    /// <summary>操作が読み込んだ・組み立てたグラフの置き場（スロット名 → 根）</summary>
    public Dictionary<string, EntityBaseCore> Slots { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// 直前の <see cref="MessageOp"/> が受けた例外の文言（例外でなければ null）。戻り値の書式（<see cref="ParityFormat.Exception"/>）は
    /// 文言を比べないので、文言を表明する期待（<see cref="ParityExpect.Message"/>）はここを読む
    /// </summary>
    public string? LastExceptionMessage { get; set; }

    /// <summary>リモート面の顧客リポジトリ（全実装先にある）</summary>
    public ICustomerRemoteRepository Customers =>
        _scope.ServiceProvider.GetRequiredService<ICustomerRemoteRepository>();

    /// <summary>リモート面の注文リポジトリ（全実装先にある）</summary>
    public IOrderRemoteRepository Orders =>
        _scope.ServiceProvider.GetRequiredService<IOrderRemoteRepository>();

    /// <summary>リモート面の明細リポジトリ（全実装先にある）</summary>
    public IOrderLineRemoteRepository Lines =>
        _scope.ServiceProvider.GetRequiredService<IOrderLineRemoteRepository>();

    /// <summary>リモート面の連絡先リポジトリ（全実装先にある）</summary>
    public IContactRemoteRepository Contacts =>
        _scope.ServiceProvider.GetRequiredService<IContactRemoteRepository>();

    /// <summary>全機能面の顧客リポジトリ（リモートには無い）</summary>
    public ICustomerRepository FullCustomers =>
        ParityBackendKinds.IsRemote(Kind)
            ? throw new InvalidOperationException(
                "The remote backend has no full-featured surface."
            )
            : _scope.ServiceProvider.GetRequiredService<ICustomerRepository>();

    /// <summary>全機能面の注文リポジトリ（リモートには無い）</summary>
    public IOrderRepository FullOrders =>
        ParityBackendKinds.IsRemote(Kind)
            ? throw new InvalidOperationException(
                "The remote backend has no full-featured surface."
            )
            : _scope.ServiceProvider.GetRequiredService<IOrderRepository>();

    /// <summary>全機能面の明細リポジトリ（リモートには無い）</summary>
    public IOrderLineRepository FullLines =>
        ParityBackendKinds.IsRemote(Kind)
            ? throw new InvalidOperationException(
                "The remote backend has no full-featured surface."
            )
            : _scope.ServiceProvider.GetRequiredService<IOrderLineRepository>();

    /// <summary>リモート面のリポジトリ（全実装先にある。キーと表名の形の手が型で引く）</summary>
    public TRepository Remote<TRepository>()
        where TRepository : notnull => _scope.ServiceProvider.GetRequiredService<TRepository>();

    /// <summary>全機能面のリポジトリ（リモートには無い。キーと表名の形の手が型で引く）</summary>
    public TRepository Full<TRepository>()
        where TRepository : notnull =>
        ParityBackendKinds.IsRemote(Kind)
            ? throw new InvalidOperationException(
                "The remote backend has no full-featured surface."
            )
            : _scope.ServiceProvider.GetRequiredService<TRepository>();

    /// <summary>SQLite の保存先の DDL（<see cref="ParityBackendOptions.CaseInsensitiveCustomerCode"/> のときは customers.code だけ照合順序を変える）</summary>
    private static string BuildDdl(ParityBackendOptions options)
    {
        const string code = "\"code\" nvarchar(20) NOT NULL";
        var ddl = new SqliteDdlGenerator().Build(BackendParityFixtureDefinition.Build());

        if (!options.CaseInsensitiveCustomerCode)
        {
            return ddl;
        }

        // 置き換えが空振りすると、外部キーが綴り違いを断って種の行を入れられない（列は図の中で customers にだけある）
        ddl.Split(code).Should().HaveCount(2);

        return ddl.Replace(code, $"{code} COLLATE NOCASE", StringComparison.Ordinal);
    }

    /// <summary>実装先を組み立てる（保存先は空のスキーマ）</summary>
    /// <param name="kind">実装先の種類</param>
    /// <param name="options">シナリオが求める条件</param>
    /// <param name="ct">キャンセルトークン</param>
    /// <param name="efCoreUserConnections">
    /// EF Core の DbContext を、接続文字列でなく、利用者が持つ 2 本の既存の接続（<c>UseSqlite(connection)</c>・持ち主は利用者）を
    /// 作るたびに交互に渡すファクトリで作るか（<see cref="ParityScenario.EfCoreUserConnections"/>。ほかの実装先には効かない）
    /// </param>
    public static async Task<ParityBackend> CreateAsync(
        ParityBackendKind kind,
        ParityBackendOptions options,
        CancellationToken ct,
        bool efCoreUserConnections = false
    )
    {
        var hooks = new List<string>();
        var recorder = new ParityHookRecorder(
            hooks,
            [
                .. (options.SkipBefore ?? []).Select(target => new ParityHookRule(
                    target,
                    ParityHookBehavior.Skip
                )),
                .. options.HookRules ?? [],
            ]
        );
        var hook = new RecordingSaveHook(recorder);

        if (kind == ParityBackendKind.InMemory)
        {
            var services = new ServiceCollection().AddGeneratedInMemoryRepositories(
                seedSampleData: false
            );

            if (options.WithHooks)
            {
                services.AddSaveHook(hook);
            }

            var provider = services.BuildServiceProvider();
            var store = provider.GetRequiredService<InMemoryDataStore>();
            var outside = new ParityRepositories(
                new InMemoryCustomerRepository(store),
                new InMemoryOrderRepository(store),
                new InMemoryOrderLineRepository(store),
                new InMemoryContactRepository(store),
                new InMemoryTokenRepository(store),
                new InMemoryTokenUseRepository(store),
                new InMemoryBlobRepository(store),
                new InMemoryBlobTagRepository(store),
                new InMemoryMainRegionRepository(store),
                new InMemoryMainRegionNoteRepository(store),
                new InMemoryEmployeeRepository(store),
                new InMemoryDepotRepository(store),
                new InMemoryDepotVisitRepository(store),
                new InMemoryCustomerNoteRepository(store),
                new InMemoryCustomerProfileRepository(store),
                new InMemoryAnchorCodeRepository(store),
                new InMemoryAnchorRepository(store),
                new InMemoryFolderRepository(store),
                new InMemoryFolderItemRepository(store)
            );

            return new ParityBackend(kind, provider, outside, hooks, null, null);
        }

        var db = SqliteTempDatabase.Create();
        await db.ResetSchemaAsync(ct);
        await db.ApplyDdlAsync(BuildDdl(options), ct);
        var connectionString = db.ReadWriteCreateConnectionString;
        var outsideProvider = new ServiceCollection()
            .AddGeneratedSqliteRepositories(connectionString)
            .AddLightJournal(connectionString)
            .BuildServiceProvider();
        var sqliteOutside = new ParityRepositories(
            outsideProvider.GetRequiredService<ICustomerRepository>(),
            outsideProvider.GetRequiredService<IOrderRepository>(),
            outsideProvider.GetRequiredService<IOrderLineRepository>(),
            outsideProvider.GetRequiredService<IContactRepository>(),
            outsideProvider.GetRequiredService<ITokenRepository>(),
            outsideProvider.GetRequiredService<ITokenUseRepository>(),
            outsideProvider.GetRequiredService<IBlobRepository>(),
            outsideProvider.GetRequiredService<IBlobTagRepository>(),
            outsideProvider.GetRequiredService<IMainRegionRepository>(),
            outsideProvider.GetRequiredService<IMainRegionNoteRepository>(),
            outsideProvider.GetRequiredService<IEmployeeRepository>(),
            outsideProvider.GetRequiredService<IDepotRepository>(),
            outsideProvider.GetRequiredService<IDepotVisitRepository>(),
            outsideProvider.GetRequiredService<ICustomerNoteRepository>(),
            outsideProvider.GetRequiredService<ICustomerProfileRepository>(),
            outsideProvider.GetRequiredService<IAnchorCodeRepository>(),
            outsideProvider.GetRequiredService<IAnchorRepository>(),
            outsideProvider.GetRequiredService<IFolderRepository>(),
            outsideProvider.GetRequiredService<IFolderItemRepository>()
        );
        var storage = new CompositeDisposable(outsideProvider, db);

        switch (kind)
        {
            case ParityBackendKind.Ado:
            {
                var services = new ServiceCollection()
                    .AddGeneratedSqliteRepositories(connectionString)
                    .AddLightJournal(connectionString);

                if (options.WithHooks)
                {
                    services.AddSaveHook(hook);
                }

                return new ParityBackend(
                    kind,
                    services.BuildServiceProvider(),
                    sqliteOutside,
                    hooks,
                    storage,
                    null
                );
            }

            case ParityBackendKind.EfCore:
            {
                // 利用者の接続を交互に渡すファクトリ（生成の DI 登録より先に置くと、その登録はファクトリを足さない。接続は
                // 実装先の破棄で、一時 DB より先に閉じる）
                var userConnections = efCoreUserConnections
                    ? new UserConnectionsFactory(connectionString)
                    : null;
                var services = new ServiceCollection();

                if (userConnections is not null)
                {
                    services.AddSingleton<IDbContextFactory<QuickErDbContext>>(userConnections);
                }

                services.AddGeneratedEfCoreRepositories(builder =>
                {
                    if (options.DisableEfCoreSavepoints)
                    {
                        builder.UseSqliteWith(
                            connectionString,
                            DisableSavepointsInterceptor.Instance
                        );
                    }
                    else if (options.RetryEfCoreFirstCommit)
                    {
                        builder.UseSqliteWith(
                            connectionString,
                            FailFirstCommitInterceptor.Instance,
                            sqlite =>
                                sqlite.ExecutionStrategy(dependencies => new RetryingStrategy(
                                    dependencies
                                ))
                        );
                    }
                    else
                    {
                        builder
                            .UseSqlite(connectionString)
                            .IgnoreServiceProviderCacheLimit()
                            .AddInterceptors(SqliteLightJournal.EfCoreInterceptor);
                    }
                });

                if (options.WithHooks)
                {
                    services.AddSaveHook(hook);
                }

                return new ParityBackend(
                    kind,
                    services.BuildServiceProvider(),
                    sqliteOutside,
                    hooks,
                    userConnections is null
                        ? storage
                        : new CompositeDisposable(userConnections, storage),
                    null
                );
            }

            case ParityBackendKind.Remote:
            {
                var server = await InProcessRemoteServer.StartAsync(
                    services =>
                    {
                        services
                            .AddGeneratedSqliteRepositories(connectionString)
                            .AddLightJournal(connectionString);

                        if (options.WithHooks)
                        {
                            services.AddSaveHook(hook);
                        }
                    },
                    app => app.MapGeneratedRemoteEndpoints(RemoteAccess.AllowAnonymous),
                    ct,
                    openApi: o => o.AddGeneratedRemoteOpenApi()
                );

                // 生成クライアントの通信を記録し、手を流し終えた後に説明書のスキーマと照らす（VerifyWireAsync）
                var wire = new OpenApiWireCheck(nameof(BackendParityFixtureDefinition));
                var waiting = new ParityWaitingHandler(wire.Handler);
                var wireClient = waiting.CreateClient(server);
                var client = new ServiceCollection()
                    .AddGeneratedHttpRemoteRepositories(_ => wireClient)
                    .BuildServiceProvider();

                return new ParityBackend(
                    kind,
                    client,
                    sqliteOutside,
                    hooks,
                    storage,
                    server,
                    wire,
                    wireClient,
                    waiting
                );
            }

            case ParityBackendKind.RemoteEfCoreOnly:
            {
                var server = await InProcessRemoteServer.StartAsync(
                    services =>
                    {
                        EfOnly.GeneratedEfCoreRepositoryServiceCollectionExtensions.AddGeneratedEfCoreRepositories(
                            services,
                            builder =>
                                builder
                                    .UseSqlite(connectionString)
                                    .IgnoreServiceProviderCacheLimit()
                                    .AddInterceptors(SqliteLightJournal.EfCoreInterceptor)
                        );

                        if (options.WithHooks)
                        {
                            EfOnly.SaveHookServiceCollectionExtensions.AddSaveHook(
                                services,
                                new EfCoreOnlyRecordingSaveHook(recorder)
                            );
                        }
                    },
                    app =>
                        EfOnly.GeneratedRemoteEndpoints.MapGeneratedRemoteEndpoints(
                            app,
                            EfOnly.RemoteAccess.AllowAnonymous
                        ),
                    ct
                );
                var waiting = new ParityWaitingHandler(new SocketsHttpHandler());
                var waitingClient = waiting.CreateClient(server);
                var client = new ServiceCollection()
                    .AddGeneratedHttpRemoteRepositories(_ => waitingClient)
                    .BuildServiceProvider();

                return new ParityBackend(
                    kind,
                    client,
                    sqliteOutside,
                    hooks,
                    storage,
                    server,
                    wireClient: waitingClient,
                    waiting: waiting
                );
            }

            default:
                throw new ArgumentOutOfRangeException(nameof(kind), kind, null);
        }
    }

    /// <summary>
    /// 保存先の全行を、型に戻した値で 1 行 1 文字列に整える（テーブル名順・キー順。除外 blob は 16 進で含める）
    /// </summary>
    public async Task<IReadOnlyList<string>> ReadStateAsync(CancellationToken ct)
    {
        var rows = new List<string>();

        foreach (
            var customer in (await Outside.Customers.GetAllAsync(ct)).OrderBy(c =>
                c.CustomerId.Value
            )
        )
        {
            rows.Add(ParityFormat.Customer(customer));
        }

        foreach (
            var order in (
                await Outside.Orders.Query().WithUnboundedBinary().ToListAsync(ct)
            ).OrderBy(o => o.OrderId.Value)
        )
        {
            rows.Add(ParityFormat.Order(order, includeBlobs: true));
        }

        foreach (var line in (await Outside.Lines.GetAllAsync(ct)).OrderBy(l => l.LineId.Value))
        {
            rows.Add(ParityFormat.Line(line));
        }

        foreach (
            var contact in (await Outside.Contacts.GetAllAsync(ct)).OrderBy(c => c.ContactId.Value)
        )
        {
            rows.Add(ParityFormat.Contact(contact));
        }

        // キーと表名の形の表（GuidKey・binary(4) の主キー・ドットを含む表名）
        rows.AddRange(await KeyShapes.ReadStateAsync(Outside, ct));

        // 自己参照の表（1 対多 2 本と 1 対 1 の後継）
        foreach (var employee in (await Outside.Employees.GetAllAsync(ct)).OrderBy(e => e.Id.Value))
        {
            rows.Add(ParityFormat.Employee(employee));
        }

        // 複合の外部キーの親子
        foreach (var depot in (await Outside.Depots.GetAllAsync(ct)).OrderBy(d => d.DepotId.Value))
        {
            rows.Add(ParityFormat.Depot(depot));
        }

        foreach (
            var visit in (await Outside.DepotVisits.GetAllAsync(ct)).OrderBy(v => v.VisitId.Value)
        )
        {
            rows.Add(ParityFormat.DepotVisit(visit));
        }

        // 自分の代替キーを参照する外部キーの表（anchor_codes は手が書かないので含めない）
        foreach (
            var anchor in (await Outside.Anchors.GetAllAsync(ct)).OrderBy(a => a.AnchorId.Value)
        )
        {
            rows.Add(ParityFormat.Anchor(anchor));
        }

        // グラフ保存の外の子（論理の外部キー・論理の一意制約。除外 blob の attachment は 16 進で含める）
        foreach (
            var note in (
                await Outside.CustomerNotes.Query().WithUnboundedBinary().ToListAsync(ct)
            ).OrderBy(n => n.NoteId.Value)
        )
        {
            rows.Add(ParityFormat.CustomerNote(note, includeBlob: true));
        }

        // 顧客の別の表への 1 対 1 の子（一意な外部キー・カスケード）
        foreach (
            var profile in (await Outside.CustomerProfiles.GetAllAsync(ct)).OrderBy(p =>
                p.ProfileId.Value
            )
        )
        {
            rows.Add(ParityFormat.CustomerProfile(profile));
        }

        // 論理の外部キーに参照アクションを付けた表（子の表の除外 blob は 16 進で含める）
        foreach (
            var folder in (await Outside.Folders.GetAllAsync(ct)).OrderBy(f => f.FolderId.Value)
        )
        {
            rows.Add(ParityFormat.Folder(folder));
        }

        foreach (
            var item in (
                await Outside.FolderItems.Query().WithUnboundedBinary().ToListAsync(ct)
            ).OrderBy(i => i.FolderItemId.Value)
        )
        {
            rows.Add(ParityFormat.FolderItem(item, includeBlob: true));
        }

        return rows;
    }

    /// <summary>
    /// リモートの実装先のサーバーへ、生成クライアントを通さずに操作の要求の本文（JSON）をそのまま送り、成功の応答の本文を返す
    /// （成功でなければ <see cref="HttpRequestException"/>）
    /// </summary>
    /// <remarks>
    /// 生成クライアントは要求の本文に全部のプロパティを書くので、プロパティを省いた本文（省いた引数は null と同じに読む）は
    /// ここからしか送れない。実装先 Remote は通信を記録するクライアントで送るので、省いた本文も説明書と照らされる。
    /// </remarks>
    /// <param name="entityRoute">エンティティの路（<c>Order</c>）</param>
    /// <param name="operation">操作の名前（名前付きクエリの名前）</param>
    /// <param name="json">要求の本文</param>
    /// <param name="ct">キャンセルトークン</param>
    public async Task<string> PostRemoteOperationAsync(
        string entityRoute,
        string operation,
        string json,
        CancellationToken ct
    )
    {
        if (_server is null)
        {
            throw new InvalidOperationException("Only a remote backend has a server to post to.");
        }

        var uri = new Uri(
            $"{_server.BaseAddress(RemotePaths.DefaultPrefix).TrimEnd('/')}/{entityRoute}/{operation}"
        );
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var ownClient = _wireClient is null ? new HttpClient() : null;
        using var response = await (_wireClient ?? ownClient!).PostAsync(uri, content, ct);
        var body = await response.Content.ReadAsStringAsync(ct);

        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"The server answered {(int)response.StatusCode}: {body}",
                null,
                response.StatusCode
            );
        }

        return body;
    }

    /// <summary>リモートの実装先のサーバーの、除外 blob の列の路（<c>{表}/{列}?id=</c>）へ要求を 1 つ送り、状態のコードを返す</summary>
    /// <param name="entityRoute">エンティティの路</param>
    /// <param name="column">列のプロパティの名前</param>
    /// <param name="id">行のキー</param>
    /// <param name="method">動詞</param>
    /// <param name="ct">キャンセルトークン</param>
    public async Task<int> SendBinaryColumnAsync(
        string entityRoute,
        string column,
        int id,
        HttpMethod method,
        CancellationToken ct
    )
    {
        if (_server is null)
        {
            throw new InvalidOperationException("Only a remote backend has a server to send to.");
        }

        var uri = new Uri(
            $"{_server.BaseAddress(RemotePaths.DefaultPrefix).TrimEnd('/')}/{entityRoute}/{column}?id={id}"
        );
        using var client = new HttpClient();
        using var request = new HttpRequestMessage(method, uri);

        if (method == HttpMethod.Put)
        {
            request.Content = new ByteArrayContent([0x01]);
        }

        using var response = await client.SendAsync(request, ct);

        return (int)response.StatusCode;
    }

    /// <summary>
    /// 実装先 Remote の生成クライアントが送り受けした JSON を、サーバーの OpenAPI の説明書と照らす（食い違えば投げる）。
    /// 通信を記録しない実装先では何もしない
    /// </summary>
    public Task VerifyWireAsync(CancellationToken ct) =>
        _wire is null || _server is null ? Task.CompletedTask : _wire.VerifyAsync(_server, ct);

    /// <summary>スコープ・コンテナ・サーバー・一時 DB を破棄する</summary>
    public async ValueTask DisposeAsync()
    {
        _scope.Dispose();
        await _provider.DisposeAsync();
        _wireClient?.Dispose();
        _wire?.Dispose();

        if (_server is not null)
        {
            await _server.DisposeAsync();
        }

        _storage?.Dispose();
    }

    /// <summary>EF Core のトランザクションが始まるたびに、その DbContext の自動セーブポイントを切る</summary>
    /// <remarks>
    /// 状態を持たないので 1 インスタンスを使い回す（インスタンスが違うと EF Core は内部のサービスプロバイダを別に作り、プロセス
    /// 全体で 20 を超えると ManyServiceProvidersCreatedWarning でほかのテストを巻き込んで失敗させる）。
    /// </remarks>
    private sealed class DisableSavepointsInterceptor : DbTransactionInterceptor
    {
        public static readonly DisableSavepointsInterceptor Instance = new();

        public override DbTransaction TransactionStarted(
            DbConnection connection,
            TransactionEndEventData eventData,
            DbTransaction result
        )
        {
            Disable(eventData);

            return result;
        }

        public override ValueTask<DbTransaction> TransactionStartedAsync(
            DbConnection connection,
            TransactionEndEventData eventData,
            DbTransaction result,
            CancellationToken cancellationToken = default
        )
        {
            Disable(eventData);

            return ValueTask.FromResult(result);
        }

        private static void Disable(TransactionEndEventData eventData)
        {
            if (eventData.Context is { } context)
            {
                context.Database.AutoSavepointsEnabled = false;
            }
        }
    }

    /// <summary>テストが起こす一時的な失敗（<see cref="RetryingStrategy"/> だけが再試行する）</summary>
    private sealed class TransientCommitFailure()
        : Exception("transient commit failure injected by the parity test");

    /// <summary><see cref="TransientCommitFailure"/> だけを再試行する実行戦略</summary>
    private sealed class RetryingStrategy(ExecutionStrategyDependencies dependencies)
        : ExecutionStrategy(
            dependencies,
            maxRetryCount: 3,
            maxRetryDelay: TimeSpan.FromMilliseconds(1)
        )
    {
        protected override bool ShouldRetryOn(Exception exception) =>
            exception is TransientCommitFailure;
    }

    /// <summary>DbContext ごとに最初のコミットだけを一時的な失敗にする</summary>
    /// <remarks>
    /// 状態は DbContext に結びつけて持つので 1 インスタンスを使い回す（<see cref="DisableSavepointsInterceptor"/> と同じ理由）。
    /// </remarks>
    private sealed class FailFirstCommitInterceptor : DbTransactionInterceptor
    {
        public static readonly FailFirstCommitInterceptor Instance = new();

        private readonly ConditionalWeakTable<DbContext, object> _failed = [];

        public override InterceptionResult TransactionCommitting(
            DbTransaction transaction,
            TransactionEventData eventData,
            InterceptionResult result
        )
        {
            FailOnce(eventData);

            return result;
        }

        public override ValueTask<InterceptionResult> TransactionCommittingAsync(
            DbTransaction transaction,
            TransactionEventData eventData,
            InterceptionResult result,
            CancellationToken cancellationToken = default
        )
        {
            FailOnce(eventData);

            return ValueTask.FromResult(result);
        }

        private void FailOnce(TransactionEventData eventData)
        {
            if (eventData.Context is { } context && _failed.TryAdd(context, new object()))
            {
                throw new TransientCommitFailure();
            }
        }
    }

    /// <summary>複数の破棄対象を順に破棄する</summary>
    /// <summary>
    /// 破棄した後に開こうとすると断る SQLite の接続（ADO.NET の契約どおり。SQL Server の接続は破棄で接続文字列を失うが、SQLite の
    /// 接続は破棄の後も開き直せるので、利用者の接続を誤って破棄する壊れ方が SQLite では見えない）
    /// </summary>
    private sealed class DisposeOnceSqliteConnection(string connectionString)
        : SqliteConnection(connectionString)
    {
        private bool _disposed;

        public override void Open()
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            base.Open();
        }

        public override Task OpenAsync(CancellationToken cancellationToken)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return base.OpenAsync(cancellationToken);
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            _disposed |= disposing;
        }
    }

    /// <summary>
    /// 利用者が持つ 2 本の既存の接続を、DbContext を作るたびに交互に渡すファクトリ（<see cref="ParityScenario.EfCoreUserConnections"/>）。
    /// 接続の持ち主は利用者（このファクトリ）で、DbContext の破棄では閉じない
    /// </summary>
    private sealed class UserConnectionsFactory : IDbContextFactory<QuickErDbContext>, IDisposable
    {
        private readonly DisposeOnceSqliteConnection[] _connections;
        private readonly DbContextOptions<QuickErDbContext>[] _options;
        private int _next = -1;

        public UserConnectionsFactory(string connectionString)
        {
            _connections = [new(connectionString), new(connectionString)];
            _options =
            [
                .. _connections.Select(connection =>
                    new DbContextOptionsBuilder<QuickErDbContext>()
                        .UseSqlite(connection)
                        .IgnoreServiceProviderCacheLimit()
                        .AddInterceptors(SqliteLightJournal.EfCoreInterceptor)
                        .Options
                ),
            ];
        }

        public QuickErDbContext CreateDbContext() =>
            new(_options[Interlocked.Increment(ref _next) & 1]);

        public void Dispose()
        {
            foreach (var connection in _connections)
            {
                connection.Dispose();
            }
        }
    }

    private sealed class CompositeDisposable(params IDisposable[] items) : IDisposable
    {
        public void Dispose()
        {
            foreach (var item in items)
            {
                item.Dispose();
            }
        }
    }

    /// <summary>実装先一致フィクスチャの 4 テーブルと社員と顧客のプロフィールの Save フック（呼び出しの記録と振る舞いは <see cref="ParityHookRecorder"/>）</summary>
    /// <remarks>書き換える値は表ごとに 1 つ（顧客の note・注文の memo・明細の discount・連絡先の label）で、操作ごとに違う値にする。社員と顧客のプロフィールは記録だけで何も書き換えない。</remarks>
    private sealed class RecordingSaveHook(ParityHookRecorder recorder)
        : ISaveHook<CustomerEntity>,
            ISaveHook<OrderEntity>,
            ISaveHook<OrderLineEntity>,
            ISaveHook<ContactEntity>,
            ISaveHook<EmployeeEntity>,
            ISaveHook<CustomerProfileEntity>,
            ISaveHook<FolderItemEntity>
    {
        /// <summary>行と、ナビゲーションでつながる行（親も子も）を記録役へ見せる</summary>
        private ParityHookRecorder Seen(EntityBaseCore entity)
        {
            var seen = new HashSet<EntityBaseCore>(ReferenceEqualityComparer.Instance) { entity };
            var waiting = new Queue<EntityBaseCore>([entity]);

            while (waiting.TryDequeue(out var row))
            {
                recorder.See(ParityFormat.KeyOf(row), change => Change(row, change));

                foreach (var next in ParityFormat.Navigations(row).SelectMany(n => n.Rows))
                {
                    if (seen.Add(next))
                    {
                        waiting.Enqueue(next);
                    }
                }
            }

            return recorder;
        }

        /// <summary>名指しされた行を書き換える</summary>
        private static void Change(EntityBaseCore entity, ParityHookRowChange change)
        {
            switch (change, entity)
            {
                case (ParityHookRowChange.Remove, _):
                    entity.MarkRemoved();
                    return;
                case (ParityHookRowChange.Keep, _):
                    entity.RowState = RowState.Updated;
                    return;
                case (ParityHookRowChange.AddRemovedLine, OrderEntity order):
                    var stored = new OrderLineEntity
                    {
                        LineId = LineIdValue.Create(ParityHookRowValues.StoredLineKey),
                        OrderId = order.OrderId,
                        Item = ItemValue.Create("stored"),
                        Quantity = QuantityValue.Create(1),
                    };
                    stored.MarkRemoved();
                    order.OrderLines.Add(stored);
                    return;
                case (ParityHookRowChange.ChangeKey, OrderEntity order):
                    order.OrderId = OrderIdValue.Create(ParityHookRowValues.ChangedKey);
                    return;
                case (ParityHookRowChange.TakeLinesOut, OrderEntity order):
                    order.OrderLines.Clear();
                    return;
                case (ParityHookRowChange.MoveLinesOffRemovedOrders, CustomerEntity customer):
                    var target = customer.Orders.First(order => !order.IsRemoved);

                    foreach (var removed in customer.Orders.Where(order => order.IsRemoved))
                    {
                        foreach (var line in removed.OrderLines)
                        {
                            line.OrderId = target.OrderId;
                            target.OrderLines.Add(line);
                        }

                        removed.OrderLines.Clear();
                    }

                    return;
                case (ParityHookRowChange.ReplaceLines, OrderEntity order):
                    order.OrderLines = [];
                    return;
                case (ParityHookRowChange.ReorderLines, OrderEntity order):
                    OrderLineEntity[] reversed = [.. order.OrderLines.Reverse()];
                    order.OrderLines.Clear();

                    foreach (var line in reversed.Append(reversed[0]))
                    {
                        order.OrderLines.Add(line);
                    }

                    return;
                case (ParityHookRowChange.AddLine, OrderEntity order):
                    var added = new OrderLineEntity
                    {
                        LineId = LineIdValue.Create(ParityHookRowValues.AddedLineKey),
                        OrderId = order.OrderId,
                        Item = ItemValue.Create("added"),
                        Quantity = QuantityValue.Create(1),
                    };
                    added.MarkAdded();
                    order.OrderLines.Add(added);
                    return;
                case (ParityHookRowChange.AddLine, CustomerEntity customer):
                    var coded = new ContactEntity
                    {
                        ContactId = ContactIdValue.Create(ParityHookRowValues.AddedLineKey),
                        Label = LabelValue.Create("added"),
                        OwnerId = customer.CustomerId,
                        CustomerCode = customer.Code,
                    };
                    coded.MarkAdded();
                    customer.ContactsByCustomerCodeCustomer.Add(coded);
                    return;
                case (_, CustomerEntity customer):
                    customer.Note = NoteValue.Create(ParityHookRowValues.Text(change));
                    break;
                case (_, OrderEntity order):
                    order.Memo = MemoValue.Create(ParityHookRowValues.Text(change));
                    break;
                case (_, OrderLineEntity line):
                    line.Discount = DiscountValue.Create(ParityHookRowValues.Number(change));
                    break;
                case (_, ContactEntity contact):
                    contact.Label = LabelValue.Create(ParityHookRowValues.Text(change));
                    break;
                default:
                    throw new InvalidOperationException($"No rewrite for {entity.GetType().Name}.");
            }

            entity.MarkUpdated();
        }

        public Task<SaveHookDecision> BeforeSaveAsync(
            CustomerEntity entity,
            SaveOperation operation,
            CancellationToken cancellationToken = default
        ) =>
            Seen(entity)
                .Before(
                    $"{operation}:{ParityFormat.KeyOf(entity)}",
                    () => entity.Note = NoteValue.Create($"hook-{operation}"),
                    () =>
                    {
                        if (entity.CustomerId is null || entity.CustomerId.Value == 0)
                        {
                            entity.CustomerId = CustomerIdValue.Create(
                                recorder.NextKey(
                                    "customers",
                                    ParityHookRecorder.AssignedCustomerKey
                                )
                            );
                        }

                        return $"{ParityFormat.KeyOf(entity)} referrer={entity.ReferrerId?.Value}";
                    },
                    () => entity.Code = CodeValue.Create(ParityHookRecorder.RewrittenCode)
                )
                .AsDecision();

        public Task AfterSaveAsync(
            CustomerEntity entity,
            SaveOperation operation,
            ISaveHookContext context,
            CancellationToken cancellationToken = default
        ) => Seen(entity).After($"{operation}:{ParityFormat.KeyOf(entity)}");

        public Task<SaveHookDecision> BeforeSaveAsync(
            OrderEntity entity,
            SaveOperation operation,
            CancellationToken cancellationToken = default
        ) =>
            Seen(entity)
                .Before(
                    $"{operation}:{ParityFormat.KeyOf(entity)}",
                    () => entity.Memo = MemoValue.Create($"hook-{operation}"),
                    () =>
                    {
                        if (entity.OrderId is null || entity.OrderId.Value == 0)
                        {
                            entity.OrderId = OrderIdValue.Create(
                                recorder.NextKey("orders", ParityHookRecorder.AssignedOrderKey)
                            );
                        }

                        return $"{ParityFormat.KeyOf(entity)} customer={entity.CustomerId?.Value}";
                    },
                    editBlobs: () =>
                    {
                        entity.Payload = PayloadValue.Create(ParityHookRecorder.HookPayload);
                        entity.Thumb = ThumbValue.Create(ParityHookRecorder.HookThumb);
                    },
                    unsetBlobs: () =>
                    {
                        entity.Payload = null;
                        entity.Thumb = ThumbValue.Create([]);
                    }
                )
                .AsDecision();

        public async Task AfterSaveAsync(
            OrderEntity entity,
            SaveOperation operation,
            ISaveHookContext context,
            CancellationToken cancellationToken = default
        )
        {
            await Seen(entity)
                .After(
                    $"{operation}:{ParityFormat.KeyOf(entity)}",
                    (property, source) =>
                        context.WriteBinaryColumnAsync(
                            property,
                            entity.OrderId.Value,
                            source,
                            cancellationToken: cancellationToken
                        ),
                    (property, path) =>
                        context.WriteBinaryColumnFromFileAsync(
                            property,
                            entity.OrderId.Value,
                            path,
                            cancellationToken
                        ),
                    sql => context.ExecuteSqlAsync(sql, null, cancellationToken)
                );
            await ParityHookKeyWrites.RunAsync(
                recorder.Log,
                (_, key, source) =>
                    context.WriteBinaryColumnAsync(
                        nameof(OrderEntity.Payload),
                        key,
                        source,
                        cancellationToken: cancellationToken
                    )
            );
        }

        public Task<SaveHookDecision> BeforeSaveAsync(
            OrderLineEntity entity,
            SaveOperation operation,
            CancellationToken cancellationToken = default
        ) =>
            Seen(entity)
                .Before(
                    $"{operation}:{ParityFormat.KeyOf(entity)}",
                    () => entity.Discount = DiscountValue.Create((int)operation + 0.5m),
                    () =>
                    {
                        if (entity.LineId is null || entity.LineId.Value == 0)
                        {
                            entity.LineId = LineIdValue.Create(
                                recorder.NextKey("order_lines", ParityHookRecorder.AssignedLineKey)
                            );
                        }

                        return $"{ParityFormat.KeyOf(entity)} order={entity.OrderId?.Value}";
                    }
                )
                .AsDecision();

        public Task AfterSaveAsync(
            OrderLineEntity entity,
            SaveOperation operation,
            ISaveHookContext context,
            CancellationToken cancellationToken = default
        ) => Seen(entity).After($"{operation}:{ParityFormat.KeyOf(entity)}");

        public Task<SaveHookDecision> BeforeSaveAsync(
            ContactEntity entity,
            SaveOperation operation,
            CancellationToken cancellationToken = default
        ) =>
            Seen(entity)
                .Before(
                    $"{operation}:{ParityFormat.KeyOf(entity)}",
                    () => entity.Label = LabelValue.Create($"hook-{operation}"),
                    () =>
                    {
                        if (entity.ContactId is null || entity.ContactId.Value == 0)
                        {
                            entity.ContactId = ContactIdValue.Create(
                                recorder.NextKey("contacts", ParityHookRecorder.AssignedContactKey)
                            );
                        }

                        return $"{ParityFormat.KeyOf(entity)} owner={entity.OwnerId?.Value} code={entity.CustomerCode?.Value}";
                    }
                )
                .AsDecision();

        public Task AfterSaveAsync(
            ContactEntity entity,
            SaveOperation operation,
            ISaveHookContext context,
            CancellationToken cancellationToken = default
        ) => Seen(entity).After($"{operation}:{ParityFormat.KeyOf(entity)}");

        // 社員は記録だけで、列を書き換えずキーも決めない（グラフ保存のフックの回数と順を比べるため）
        public Task<SaveHookDecision> BeforeSaveAsync(
            EmployeeEntity entity,
            SaveOperation operation,
            CancellationToken cancellationToken = default
        ) =>
            Seen(entity)
                .Before(
                    $"{operation}:{ParityFormat.KeyOf(entity)}",
                    () => { },
                    () => ParityFormat.KeyOf(entity)
                )
                .AsDecision();

        public Task AfterSaveAsync(
            EmployeeEntity entity,
            SaveOperation operation,
            ISaveHookContext context,
            CancellationToken cancellationToken = default
        ) => Seen(entity).After($"{operation}:{ParityFormat.KeyOf(entity)}");

        // 顧客のプロフィール（1 対 1 の子）も記録だけで、列を書き換えずキーも決めない
        public Task<SaveHookDecision> BeforeSaveAsync(
            CustomerProfileEntity entity,
            SaveOperation operation,
            CancellationToken cancellationToken = default
        ) =>
            Seen(entity)
                .Before(
                    $"{operation}:{ParityFormat.KeyOf(entity)}",
                    () => { },
                    () => ParityFormat.KeyOf(entity)
                )
                .AsDecision();

        public Task AfterSaveAsync(
            CustomerProfileEntity entity,
            SaveOperation operation,
            ISaveHookContext context,
            CancellationToken cancellationToken = default
        ) => Seen(entity).After($"{operation}:{ParityFormat.KeyOf(entity)}");

        // フォルダーの中身は記録と、手が頼んだキーでの blob の書き込み（ParityHookKeyWrites）
        public Task<SaveHookDecision> BeforeSaveAsync(
            FolderItemEntity entity,
            SaveOperation operation,
            CancellationToken cancellationToken = default
        ) =>
            Seen(entity)
                .Before(
                    $"{operation}:{ParityFormat.KeyOf(entity)}",
                    () => { },
                    () => ParityFormat.KeyOf(entity)
                )
                .AsDecision();

        public async Task AfterSaveAsync(
            FolderItemEntity entity,
            SaveOperation operation,
            ISaveHookContext context,
            CancellationToken cancellationToken = default
        )
        {
            await Seen(entity).After($"{operation}:{ParityFormat.KeyOf(entity)}");

            if (ParityHookCaptionEdits.Take(recorder.Log))
            {
                entity.ItemCaption = ItemCaptionValue.Create(ParityHookCaptionEdits.Caption);
            }

            await ParityHookKeyWrites.RunAsync(
                recorder.Log,
                (property, key, source) =>
                    context.WriteBinaryColumnAsync(
                        property ?? nameof(FolderItemEntity.Scan),
                        key,
                        source,
                        cancellationToken: cancellationToken
                    )
            );
        }
    }

    /// <summary>
    /// EF Core 単独で生成したサーバーの 4 テーブルと社員と顧客のプロフィールの Save フック（<see cref="RecordingSaveHook"/> と同じ呼び出しの形・同じ書き換え。
    /// 型が別の名前空間なので別のクラスにする）
    /// </summary>
    private sealed class EfCoreOnlyRecordingSaveHook(ParityHookRecorder recorder)
        : EfOnly.ISaveHook<EfOnly.CustomerEntity>,
            EfOnly.ISaveHook<EfOnly.OrderEntity>,
            EfOnly.ISaveHook<EfOnly.OrderLineEntity>,
            EfOnly.ISaveHook<EfOnly.ContactEntity>,
            EfOnly.ISaveHook<EfOnly.EmployeeEntity>,
            EfOnly.ISaveHook<EfOnly.CustomerProfileEntity>,
            EfOnly.ISaveHook<EfOnly.FolderItemEntity>
    {
        /// <summary>
        /// 行とカスケードの下の行を 1 度ずつ記録役へ見せる（サーバーが受け取ったグラフの行は親への参照を持たない。自己参照の行は輪になる）
        /// </summary>
        private ParityHookRecorder Seen(EfOnly.EntityBaseCore entity)
        {
            var seen = new HashSet<EfOnly.EntityBaseCore>(ReferenceEqualityComparer.Instance)
            {
                entity,
            };
            var waiting = new Queue<EfOnly.EntityBaseCore>([entity]);

            while (waiting.TryDequeue(out var row))
            {
                var key = row switch
                {
                    EfOnly.CustomerEntity c => $"customers/{c.CustomerId?.Value}",
                    EfOnly.OrderEntity o => $"orders/{o.OrderId?.Value}",
                    EfOnly.OrderLineEntity l => $"order_lines/{l.LineId?.Value}",
                    EfOnly.ContactEntity c => $"contacts/{c.ContactId?.Value}",
                    _ => null,
                };

                if (key is not null)
                {
                    var target = row;
                    recorder.See(key, change => Change(target, change));
                }

                foreach (var child in row.EnumerateCascadeChildren())
                {
                    if (seen.Add(child))
                    {
                        waiting.Enqueue(child);
                    }
                }
            }

            return recorder;
        }

        /// <summary>名指しされた行を書き換える</summary>
        private static void Change(EfOnly.EntityBaseCore entity, ParityHookRowChange change)
        {
            switch (change, entity)
            {
                case (ParityHookRowChange.Remove, _):
                    entity.MarkRemoved();
                    return;
                case (ParityHookRowChange.Keep, _):
                    entity.RowState = EfOnly.RowState.Updated;
                    return;
                case (ParityHookRowChange.AddRemovedLine, EfOnly.OrderEntity order):
                    var stored = new EfOnly.OrderLineEntity
                    {
                        LineId = EfOnly.LineIdValue.Create(ParityHookRowValues.StoredLineKey),
                        OrderId = order.OrderId,
                        Item = EfOnly.ItemValue.Create("stored"),
                        Quantity = EfOnly.QuantityValue.Create(1),
                    };
                    stored.MarkRemoved();
                    order.OrderLines.Add(stored);
                    return;
                case (ParityHookRowChange.ChangeKey, EfOnly.OrderEntity order):
                    order.OrderId = EfOnly.OrderIdValue.Create(ParityHookRowValues.ChangedKey);
                    return;
                case (ParityHookRowChange.TakeLinesOut, EfOnly.OrderEntity order):
                    order.OrderLines.Clear();
                    return;
                case (
                    ParityHookRowChange.MoveLinesOffRemovedOrders,
                    EfOnly.CustomerEntity customer
                ):
                    var target = customer.Orders.First(order => !order.IsRemoved);

                    foreach (var removed in customer.Orders.Where(order => order.IsRemoved))
                    {
                        foreach (var line in removed.OrderLines)
                        {
                            line.OrderId = target.OrderId;
                            target.OrderLines.Add(line);
                        }

                        removed.OrderLines.Clear();
                    }

                    return;
                case (ParityHookRowChange.ReplaceLines, EfOnly.OrderEntity order):
                    order.OrderLines = [];
                    return;
                case (ParityHookRowChange.ReorderLines, EfOnly.OrderEntity order):
                    EfOnly.OrderLineEntity[] reversed = [.. order.OrderLines.Reverse()];
                    order.OrderLines.Clear();

                    foreach (var line in reversed.Append(reversed[0]))
                    {
                        order.OrderLines.Add(line);
                    }

                    return;
                case (ParityHookRowChange.AddLine, EfOnly.OrderEntity order):
                    var added = new EfOnly.OrderLineEntity
                    {
                        LineId = EfOnly.LineIdValue.Create(ParityHookRowValues.AddedLineKey),
                        OrderId = order.OrderId,
                        Item = EfOnly.ItemValue.Create("added"),
                        Quantity = EfOnly.QuantityValue.Create(1),
                    };
                    added.MarkAdded();
                    order.OrderLines.Add(added);
                    return;
                case (ParityHookRowChange.AddLine, EfOnly.CustomerEntity customer):
                    var coded = new EfOnly.ContactEntity
                    {
                        ContactId = EfOnly.ContactIdValue.Create(ParityHookRowValues.AddedLineKey),
                        Label = EfOnly.LabelValue.Create("added"),
                        OwnerId = customer.CustomerId,
                        CustomerCode = customer.Code,
                    };
                    coded.MarkAdded();
                    customer.ContactsByCustomerCodeCustomer.Add(coded);
                    return;
                case (_, EfOnly.CustomerEntity customer):
                    customer.Note = EfOnly.NoteValue.Create(ParityHookRowValues.Text(change));
                    break;
                case (_, EfOnly.OrderEntity order):
                    order.Memo = EfOnly.MemoValue.Create(ParityHookRowValues.Text(change));
                    break;
                case (_, EfOnly.OrderLineEntity line):
                    line.Discount = EfOnly.DiscountValue.Create(ParityHookRowValues.Number(change));
                    break;
                case (_, EfOnly.ContactEntity contact):
                    contact.Label = EfOnly.LabelValue.Create(ParityHookRowValues.Text(change));
                    break;
                default:
                    throw new InvalidOperationException($"No rewrite for {entity.GetType().Name}.");
            }

            entity.MarkUpdated();
        }

        public Task<EfOnly.SaveHookDecision> BeforeSaveAsync(
            EfOnly.CustomerEntity entity,
            EfOnly.SaveOperation operation,
            CancellationToken cancellationToken = default
        ) =>
            Seen(entity)
                .Before(
                    $"{operation}:customers/{entity.CustomerId?.Value}",
                    () => entity.Note = EfOnly.NoteValue.Create($"hook-{operation}"),
                    () =>
                    {
                        if (entity.CustomerId is null || entity.CustomerId.Value == 0)
                        {
                            entity.CustomerId = EfOnly.CustomerIdValue.Create(
                                recorder.NextKey(
                                    "customers",
                                    ParityHookRecorder.AssignedCustomerKey
                                )
                            );
                        }

                        return $"customers/{entity.CustomerId?.Value} referrer={entity.ReferrerId?.Value}";
                    },
                    () => entity.Code = EfOnly.CodeValue.Create(ParityHookRecorder.RewrittenCode)
                )
                .AsEfOnlyDecision();

        public Task AfterSaveAsync(
            EfOnly.CustomerEntity entity,
            EfOnly.SaveOperation operation,
            EfOnly.ISaveHookContext context,
            CancellationToken cancellationToken = default
        ) => Seen(entity).After($"{operation}:customers/{entity.CustomerId?.Value}");

        public Task<EfOnly.SaveHookDecision> BeforeSaveAsync(
            EfOnly.OrderEntity entity,
            EfOnly.SaveOperation operation,
            CancellationToken cancellationToken = default
        ) =>
            Seen(entity)
                .Before(
                    $"{operation}:orders/{entity.OrderId?.Value}",
                    () => entity.Memo = EfOnly.MemoValue.Create($"hook-{operation}"),
                    () =>
                    {
                        if (entity.OrderId is null || entity.OrderId.Value == 0)
                        {
                            entity.OrderId = EfOnly.OrderIdValue.Create(
                                recorder.NextKey("orders", ParityHookRecorder.AssignedOrderKey)
                            );
                        }

                        return $"orders/{entity.OrderId?.Value} customer={entity.CustomerId?.Value}";
                    },
                    editBlobs: () =>
                    {
                        entity.Payload = EfOnly.PayloadValue.Create(ParityHookRecorder.HookPayload);
                        entity.Thumb = EfOnly.ThumbValue.Create(ParityHookRecorder.HookThumb);
                    },
                    unsetBlobs: () =>
                    {
                        entity.Payload = null;
                        entity.Thumb = EfOnly.ThumbValue.Create([]);
                    }
                )
                .AsEfOnlyDecision();

        public async Task AfterSaveAsync(
            EfOnly.OrderEntity entity,
            EfOnly.SaveOperation operation,
            EfOnly.ISaveHookContext context,
            CancellationToken cancellationToken = default
        )
        {
            await Seen(entity)
                .After(
                    $"{operation}:orders/{entity.OrderId?.Value}",
                    (property, source) =>
                        context.WriteBinaryColumnAsync(
                            property,
                            entity.OrderId!.Value,
                            source,
                            cancellationToken: cancellationToken
                        ),
                    (property, path) =>
                        context.WriteBinaryColumnFromFileAsync(
                            property,
                            entity.OrderId!.Value,
                            path,
                            cancellationToken
                        ),
                    sql => context.ExecuteSqlAsync(sql, null, cancellationToken)
                );
            await ParityHookKeyWrites.RunAsync(
                recorder.Log,
                (_, key, source) =>
                    context.WriteBinaryColumnAsync(
                        nameof(EfOnly.OrderEntity.Payload),
                        key,
                        source,
                        cancellationToken: cancellationToken
                    )
            );
        }

        public Task<EfOnly.SaveHookDecision> BeforeSaveAsync(
            EfOnly.OrderLineEntity entity,
            EfOnly.SaveOperation operation,
            CancellationToken cancellationToken = default
        ) =>
            Seen(entity)
                .Before(
                    $"{operation}:order_lines/{entity.LineId?.Value}",
                    () => entity.Discount = EfOnly.DiscountValue.Create((int)operation + 0.5m),
                    () =>
                    {
                        if (entity.LineId is null || entity.LineId.Value == 0)
                        {
                            entity.LineId = EfOnly.LineIdValue.Create(
                                recorder.NextKey("order_lines", ParityHookRecorder.AssignedLineKey)
                            );
                        }

                        return $"order_lines/{entity.LineId?.Value} order={entity.OrderId?.Value}";
                    }
                )
                .AsEfOnlyDecision();

        public Task AfterSaveAsync(
            EfOnly.OrderLineEntity entity,
            EfOnly.SaveOperation operation,
            EfOnly.ISaveHookContext context,
            CancellationToken cancellationToken = default
        ) => Seen(entity).After($"{operation}:order_lines/{entity.LineId?.Value}");

        public Task<EfOnly.SaveHookDecision> BeforeSaveAsync(
            EfOnly.ContactEntity entity,
            EfOnly.SaveOperation operation,
            CancellationToken cancellationToken = default
        ) =>
            Seen(entity)
                .Before(
                    $"{operation}:contacts/{entity.ContactId?.Value}",
                    () => entity.Label = EfOnly.LabelValue.Create($"hook-{operation}"),
                    () =>
                    {
                        if (entity.ContactId is null || entity.ContactId.Value == 0)
                        {
                            entity.ContactId = EfOnly.ContactIdValue.Create(
                                recorder.NextKey("contacts", ParityHookRecorder.AssignedContactKey)
                            );
                        }

                        return $"contacts/{entity.ContactId?.Value} owner={entity.OwnerId?.Value} code={entity.CustomerCode?.Value}";
                    }
                )
                .AsEfOnlyDecision();

        public Task AfterSaveAsync(
            EfOnly.ContactEntity entity,
            EfOnly.SaveOperation operation,
            EfOnly.ISaveHookContext context,
            CancellationToken cancellationToken = default
        ) => Seen(entity).After($"{operation}:contacts/{entity.ContactId?.Value}");

        public Task<EfOnly.SaveHookDecision> BeforeSaveAsync(
            EfOnly.EmployeeEntity entity,
            EfOnly.SaveOperation operation,
            CancellationToken cancellationToken = default
        ) =>
            Seen(entity)
                .Before(
                    $"{operation}:employees/{entity.Id?.Value}",
                    () => { },
                    () => $"employees/{entity.Id?.Value}"
                )
                .AsEfOnlyDecision();

        public Task AfterSaveAsync(
            EfOnly.EmployeeEntity entity,
            EfOnly.SaveOperation operation,
            EfOnly.ISaveHookContext context,
            CancellationToken cancellationToken = default
        ) => Seen(entity).After($"{operation}:employees/{entity.Id?.Value}");

        public Task<EfOnly.SaveHookDecision> BeforeSaveAsync(
            EfOnly.CustomerProfileEntity entity,
            EfOnly.SaveOperation operation,
            CancellationToken cancellationToken = default
        ) =>
            Seen(entity)
                .Before(
                    $"{operation}:customer_profiles/{entity.ProfileId?.Value}",
                    () => { },
                    () => $"customer_profiles/{entity.ProfileId?.Value}"
                )
                .AsEfOnlyDecision();

        public Task AfterSaveAsync(
            EfOnly.CustomerProfileEntity entity,
            EfOnly.SaveOperation operation,
            EfOnly.ISaveHookContext context,
            CancellationToken cancellationToken = default
        ) => Seen(entity).After($"{operation}:customer_profiles/{entity.ProfileId?.Value}");

        public Task<EfOnly.SaveHookDecision> BeforeSaveAsync(
            EfOnly.FolderItemEntity entity,
            EfOnly.SaveOperation operation,
            CancellationToken cancellationToken = default
        ) =>
            Seen(entity)
                .Before(
                    $"{operation}:folder_items/{entity.FolderItemId?.Value}",
                    () => { },
                    () => $"folder_items/{entity.FolderItemId?.Value}"
                )
                .AsEfOnlyDecision();

        public async Task AfterSaveAsync(
            EfOnly.FolderItemEntity entity,
            EfOnly.SaveOperation operation,
            EfOnly.ISaveHookContext context,
            CancellationToken cancellationToken = default
        )
        {
            await Seen(entity).After($"{operation}:folder_items/{entity.FolderItemId?.Value}");

            if (ParityHookCaptionEdits.Take(recorder.Log))
            {
                entity.ItemCaption = EfOnly.ItemCaptionValue.Create(ParityHookCaptionEdits.Caption);
            }

            await ParityHookKeyWrites.RunAsync(
                recorder.Log,
                (property, key, source) =>
                    context.WriteBinaryColumnAsync(
                        property ?? nameof(EfOnly.FolderItemEntity.Scan),
                        key,
                        source,
                        cancellationToken: cancellationToken
                    )
            );
        }
    }
}

/// <summary><see cref="ParityHookRecorder.Before"/> の答え（続けるか、飛ばすならその理由）</summary>
/// <param name="Proceeds">続けるか</param>
/// <param name="Reason">飛ばす理由（続けるときは null）</param>
public readonly record struct ParityHookAnswer(bool Proceeds, string? Reason)
{
    /// <summary>続ける</summary>
    public static ParityHookAnswer Continue => new(true, null);

    /// <summary>理由つきで飛ばす</summary>
    /// <param name="reason">理由（null は理由なし）</param>
    public static ParityHookAnswer Skip(string? reason) => new(false, reason);
}

/// <summary>
/// <see cref="ParityHookRecorder.Before"/> の答えを、実装先ごとの <c>SaveHookDecision</c> へ写す拡張（理由はそのまま渡す）
/// </summary>
internal static class ParityHookDecisionExtensions
{
    /// <summary>答えを <see cref="SaveHookDecision"/> へ写す</summary>
    /// <param name="answer">答え</param>
    public static async Task<SaveHookDecision> AsDecision(this Task<ParityHookAnswer> answer) =>
        await answer.ConfigureAwait(false) is { Proceeds: false } skip
            ? SaveHookDecision.Skip(skip.Reason)
            : SaveHookDecision.Proceed;

    /// <summary>答えを EF Core 単独のフィクスチャの <c>SaveHookDecision</c> へ写す</summary>
    /// <param name="answer">答え</param>
    public static async Task<EfOnly.SaveHookDecision> AsEfOnlyDecision(
        this Task<ParityHookAnswer> answer
    ) =>
        await answer.ConfigureAwait(false) is { Proceeds: false } skip
            ? EfOnly.SaveHookDecision.Skip(skip.Reason)
            : EfOnly.SaveHookDecision.Proceed;
}

/// <summary>規則が名指しした行の書き換え（<see cref="ParityHookRecorder.See"/>）</summary>
public enum ParityHookRowChange
{
    /// <summary>Before が値を書き換えて更新の印を付ける（<see cref="ParityHookRowValues.Before"/>）</summary>
    EditBefore,

    /// <summary>After が値を書き換えて更新の印を付ける（<see cref="ParityHookRowValues.After"/>）</summary>
    EditAfter,

    /// <summary>削除の印を付ける</summary>
    Remove,

    /// <summary>更新の印へ付け直す</summary>
    Keep,

    /// <summary>注文に、保存先にある明細（<see cref="ParityHookRowValues.StoredLineKey"/>）を削除の印つきで足す</summary>
    AddRemovedLine,

    /// <summary>主キーを <see cref="ParityHookRowValues.ChangedKey"/> へ書き換える</summary>
    ChangeKey,

    /// <summary>注文に新しい明細、顧客に 顧客コードの新しい連絡先（キーは <see cref="ParityHookRowValues.AddedLineKey"/>）を足す</summary>
    AddLine,

    /// <summary>注文のコレクションから明細を全部外す（印は付けない）</summary>
    TakeLinesOut,

    /// <summary>注文の明細のコレクションを、空の新しいコレクションへ差し替える</summary>
    ReplaceLines,

    /// <summary>注文の明細を逆の順に並べ替え、先頭の明細をもう 1 度足す（コレクションはそのまま）</summary>
    ReorderLines,

    /// <summary>顧客の、削除の印の注文の明細を全部、印の無い最初の注文へ外部キーごと移す</summary>
    MoveLinesOffRemovedOrders,
}

/// <summary>行の書き換えが入れる値（顧客の note・注文の memo・連絡先の label は文字列、明細の discount は数）</summary>
public static class ParityHookRowValues
{
    /// <summary>Before が入れる文字列</summary>
    public const string Before = "before-edit";

    /// <summary>After が入れる文字列</summary>
    public const string After = "after-edit";

    /// <summary>書き換えた後の主キー（保存先のどの行のキーでもない）</summary>
    public const int ChangedKey = 777;

    /// <summary>足す明細と連絡先のキー（保存先のどの行のキーでもない）</summary>
    public const int AddedLineKey = 304;

    /// <summary>削除の印つきで足す明細のキー（シナリオが種まきで置く行）</summary>
    public const int StoredLineKey = 1905;

    /// <summary>書き換えが入れる文字列</summary>
    /// <param name="change">書き換え</param>
    public static string Text(ParityHookRowChange change) =>
        change == ParityHookRowChange.EditBefore ? Before : After;

    /// <summary>書き換えが明細の discount へ入れる数</summary>
    /// <param name="change">書き換え</param>
    public static decimal Number(ParityHookRowChange change) =>
        change == ParityHookRowChange.EditBefore ? 41.5m : 42.5m;
}

/// <summary>
/// Save フックの呼び出しを記録し、<see cref="ParityHookRule"/> の最初に当たった規則の振る舞いをする（当たらなければ記録だけして
/// 続ける）。呼び出しは <c>操作:表/キー</c> の形
/// </summary>
public sealed class ParityHookRecorder(List<string> log, IReadOnlyList<ParityHookRule> rules)
{
    /// <summary>記録の並び（実装先ごとに 1 つ。手とフックが同じ実装先の頼みを引く鍵にする）</summary>
    internal List<string> Log => log;

    /// <summary><see cref="ParityHookBehavior.AssignKey"/> が顧客に決めるキー</summary>
    public const int AssignedCustomerKey = 900;

    /// <summary><see cref="ParityHookBehavior.AssignKey"/> が注文に決めるキー</summary>
    public const int AssignedOrderKey = 9000;

    /// <summary><see cref="ParityHookBehavior.AssignKey"/> が明細に決めるキー</summary>
    public const int AssignedLineKey = 90000;

    /// <summary><see cref="ParityHookBehavior.AssignKey"/> が連絡先に決めるキー</summary>
    public const int AssignedContactKey = 950;

    /// <summary><see cref="ParityHookBehavior.EditKeyThenContinue"/> が顧客に書く code</summary>
    public const string RewrittenCode = "HOOKED";

    /// <summary>
    /// <see cref="ParityHookRule.Row"/> のキーに続けて、同じキーの行のうち先に見えたものを名指す（2 か所に置いた 1 つの実体は、リモートの
    /// サーバーでは別々の 2 つになる）
    /// </summary>
    internal const string FirstCopy = "#first";

    /// <summary>
    /// 記録の並び（実装先ごとに 1 つ・リモートのサーバーのフックも同じ並びへ書く）→ 保存ごとの表ごとの <see cref="ParityHookBehavior.AssignKey"/> の回数
    /// </summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<
        List<string>,
        Dictionary<string, int>
    > AssignedCounts = new();

    /// <summary>
    /// 記録の並び → 今の保存でフックに見えた行のキーごとの書き換え（<see cref="See"/>）
    /// </summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<
        List<string>,
        Dictionary<string, Action<ParityHookRowChange>>
    > SeenRows = new();

    /// <summary>
    /// 保存を始める（その実装先の <see cref="ParityHookBehavior.AssignKey"/> の通し番号を表ごとに 0 へ戻す。グラフ保存の手が保存の前に呼ぶ）
    /// </summary>
    /// <param name="log">実装先の記録の並び（<see cref="ParityBackend.Hooks"/>）</param>
    public static void BeginSave(List<string> log)
    {
        var counts = AssignedCounts.GetOrCreateValue(log);

        lock (counts)
        {
            counts.Clear();
        }

        var seen = SeenRows.GetOrCreateValue(log);

        lock (seen)
        {
            seen.Clear();
        }
    }

    /// <summary>
    /// フックに見えた行を覚える（同じ保存の後の呼び出しが <see cref="ParityHookRule.Row"/> で名指しして書き換えるため。同じキーは後の行が勝ち、
    /// 先に見えた行は <see cref="FirstCopy"/> を付けて名指す）
    /// </summary>
    /// <param name="key">行のキー（<c>orders/10</c> の形）</param>
    /// <param name="change">その行を書き換える</param>
    public void See(string key, Action<ParityHookRowChange> change)
    {
        var seen = SeenRows.GetOrCreateValue(log);

        lock (seen)
        {
            seen[key] = change;
            seen.TryAdd(key + FirstCopy, change);
        }
    }

    /// <summary>規則が名指しした、同じ保存の中で見えた行を書き換える（見えていない行を名指したら規則の書き誤り）</summary>
    /// <param name="rule">規則</param>
    /// <param name="change">書き換え</param>
    private void ChangeRow(ParityHookRule rule, ParityHookRowChange change)
    {
        var seen = SeenRows.GetOrCreateValue(log);
        Action<ParityHookRowChange>? apply;

        lock (seen)
        {
            seen.TryGetValue(rule.Row ?? "", out apply);
        }

        (
            apply
            ?? throw new InvalidOperationException(
                $"The rule on {rule.Target} rewrites '{rule.Row}', which no hook call of this save has seen."
            )
        )(change);
    }

    /// <summary>
    /// 保存の中で <paramref name="table"/> に決めるキー：最初は <paramref name="first"/>（<see cref="AssignedCustomerKey"/> など）、2 つ目からは
    /// 1 ずつ足す（同じ保存で同じ型の新しい行が 2 つ以上あっても違うキーになる。最初のキーは保存ごとに同じ）
    /// </summary>
    /// <param name="table">表</param>
    /// <param name="first">最初のキー</param>
    public int NextKey(string table, int first)
    {
        var counts = AssignedCounts.GetOrCreateValue(log);

        lock (counts)
        {
            var assigned = counts.GetValueOrDefault(table);
            counts[table] = assigned + 1;

            return first + assigned;
        }
    }

    /// <summary>Before：記録し、振る舞いに従って値を書き換え、続けるか飛ばすか（飛ばすなら規則の理由つき）を返すか、投げる</summary>
    /// <param name="call">呼び出し（<c>操作:表/キー</c>）</param>
    /// <param name="edit">値を書き換える（<see cref="ParityHookBehavior.EditThenSkip"/> と <see cref="ParityHookBehavior.EditThenContinue"/>）</param>
    /// <param name="assignKey">未設定のキーを決め、決めた後の行のキーと外部キーを返す（<see cref="ParityHookBehavior.AssignKey"/>）</param>
    /// <param name="editKey">顧客の code を書き換える（<see cref="ParityHookBehavior.EditKeyThenContinue"/>・顧客だけが渡す）</param>
    /// <param name="editBlobs">注文の除外 blob を書き換える（<see cref="ParityHookBehavior.EditBlobsThenContinue"/>・注文だけが渡す）</param>
    /// <param name="unsetBlobs">注文の除外 blob を未取得の形へ戻す（<see cref="ParityHookBehavior.UnsetBlobsThenContinue"/>・注文だけが渡す）</param>
    public Task<ParityHookAnswer> Before(
        string call,
        Action edit,
        Func<string> assignKey,
        Action? editKey = null,
        Action? editBlobs = null,
        Action? unsetBlobs = null
    )
    {
        Record("Before", call);

        var rule = RuleOf(call);

        if (rule is { FirstCallOnly: true } && CallsBefore(call) > 0)
        {
            rule = null;
        }

        switch (rule?.Behavior ?? ParityHookBehavior.Record)
        {
            case ParityHookBehavior.Skip:
                return Task.FromResult(ParityHookAnswer.Skip(rule?.Reason));
            case ParityHookBehavior.EditThenSkip:
                edit();
                return Task.FromResult(ParityHookAnswer.Skip(rule?.Reason));
            case ParityHookBehavior.EditThenContinue:
                edit();
                return Task.FromResult(ParityHookAnswer.Continue);
            case ParityHookBehavior.ThrowBefore:
                Record(ParityStep.HookThrewPrefix + "Before", call);
                throw new ParityHookException($"Before {call}");
            case ParityHookBehavior.AssignKey:
                Record("Before", "AssignKey:" + assignKey());
                return Task.FromResult(ParityHookAnswer.Continue);
            case ParityHookBehavior.EditKeyThenContinue:
                (
                    editKey
                    ?? throw new InvalidOperationException(
                        $"The rule that rewrites the code applies to customers only, not to {call}."
                    )
                )();
                return Task.FromResult(ParityHookAnswer.Continue);
            case ParityHookBehavior.EditBlobsThenContinue:
                (
                    editBlobs
                    ?? throw new InvalidOperationException(
                        $"The rule that rewrites the excluded blobs applies to orders only, not to {call}."
                    )
                )();
                return Task.FromResult(ParityHookAnswer.Continue);
            case ParityHookBehavior.UnsetBlobsThenContinue:
                (
                    unsetBlobs
                    ?? throw new InvalidOperationException(
                        $"The rule that unsets the excluded blobs applies to orders only, not to {call}."
                    )
                )();
                return Task.FromResult(ParityHookAnswer.Continue);
            case ParityHookBehavior.EditRowThenContinue:
                ChangeRow(rule!, ParityHookRowChange.EditBefore);
                return Task.FromResult(ParityHookAnswer.Continue);
            case ParityHookBehavior.RemoveRowThenContinue:
                ChangeRow(rule!, ParityHookRowChange.Remove);
                return Task.FromResult(ParityHookAnswer.Continue);
            case ParityHookBehavior.KeepRowThenContinue:
                ChangeRow(rule!, ParityHookRowChange.Keep);
                return Task.FromResult(ParityHookAnswer.Continue);
            case ParityHookBehavior.AddRemovedLineThenContinue:
                ChangeRow(rule!, ParityHookRowChange.AddRemovedLine);
                return Task.FromResult(ParityHookAnswer.Continue);
            case ParityHookBehavior.TakeLinesOutThenContinue:
                ChangeRow(rule!, ParityHookRowChange.TakeLinesOut);
                return Task.FromResult(ParityHookAnswer.Continue);
            case ParityHookBehavior.MoveLinesThenContinue:
                ChangeRow(rule!, ParityHookRowChange.MoveLinesOffRemovedOrders);
                return Task.FromResult(ParityHookAnswer.Continue);
            default:
                return Task.FromResult(ParityHookAnswer.Continue);
        }
    }

    /// <summary><see cref="ParityHookBehavior.AfterWriteBlob"/> が注文の payload へ Stream で書く値</summary>
    public static byte[] HookPayload => [0xB1, 0xB2, 0xB3, 0xB4, 0xB5, 0xB6, 0xB7, 0xB8];

    /// <summary><see cref="ParityHookBehavior.AfterWriteBlob"/> が注文の thumb へファイル糖衣で書く値</summary>
    public static byte[] HookThumb => [0xC1, 0xC2, 0xC3];

    /// <summary><see cref="ParityHookBehavior.AfterExecuteSql"/> が流す SQL（顧客 2 の note を書く＝保存した行と別の表の行）</summary>
    public const string AuditSql = "UPDATE customers SET note = 'audit' WHERE customer_id = 2";

    /// <summary><see cref="ParityHookBehavior.AfterWriteNonExcludedColumn"/> が書こうとする注文の除外していない列のプロパティ名</summary>
    public const string NonExcludedColumn = "Memo";

    /// <summary><see cref="ParityHookBehavior.AfterWriteUnknownColumn"/> が書こうとする、注文に無いプロパティ名</summary>
    public const string UnknownColumn = "NoSuchColumn";

    /// <summary>
    /// After：記録し、振る舞いが <see cref="ParityHookBehavior.ThrowAfter"/> なら投げ、<see cref="ParityHookBehavior.AfterWriteBlob"/>・
    /// <see cref="ParityHookBehavior.AfterWriteNonExcludedColumn"/>・<see cref="ParityHookBehavior.AfterWriteUnknownColumn"/>・
    /// <see cref="ParityHookBehavior.AfterExecuteSql"/> なら context で書く（書く処理を渡さない表＝注文以外に当てたら書き誤り）
    /// </summary>
    /// <param name="call">呼び出し（<c>操作:表/キー</c>）</param>
    /// <param name="writeStream">プロパティ名と Stream で書く（context の <c>WriteBinaryColumnAsync</c>。注文だけが渡す）</param>
    /// <param name="writeFile">プロパティ名とファイルのパスで書く（context の <c>WriteBinaryColumnFromFileAsync</c>。注文だけが渡す）</param>
    /// <param name="executeSql">context で SQL を流す（注文だけが渡す）</param>
    public async Task After(
        string call,
        Func<string, Stream, Task<bool>>? writeStream = null,
        Func<string, string, Task<bool>>? writeFile = null,
        Func<string, Task<int>>? executeSql = null
    )
    {
        Record("After", call);

        switch (BehaviorOf(call))
        {
            case ParityHookBehavior.ThrowAfter:
                Record(ParityStep.HookThrewPrefix + "After", call);
                throw new ParityHookException($"After {call}");
            case ParityHookBehavior.AfterWriteBlob:
                await WriteBlobsAsync(
                    writeStream ?? throw NotOnOrders(call),
                    writeFile ?? throw NotOnOrders(call)
                );
                break;
            case ParityHookBehavior.AfterWriteNonExcludedColumn:
                await WriteOneAsync(writeStream ?? throw NotOnOrders(call), NonExcludedColumn);
                break;
            case ParityHookBehavior.AfterWriteUnknownColumn:
                await WriteOneAsync(writeStream ?? throw NotOnOrders(call), UnknownColumn);
                break;
            case ParityHookBehavior.AfterExecuteSql:
                await (executeSql ?? throw NotOnOrders(call))(AuditSql);
                break;
            case ParityHookBehavior.AfterEditRow:
                ChangeRow(RuleOf(call)!, ParityHookRowChange.EditAfter);
                break;
            case ParityHookBehavior.AfterChangeRowKey:
                ChangeRow(RuleOf(call)!, ParityHookRowChange.ChangeKey);
                break;
            case ParityHookBehavior.AfterAddLine:
                ChangeRow(RuleOf(call)!, ParityHookRowChange.AddLine);
                break;
            case ParityHookBehavior.AfterReplaceLines:
                ChangeRow(RuleOf(call)!, ParityHookRowChange.ReplaceLines);
                break;
            case ParityHookBehavior.AfterReorderLines:
                ChangeRow(RuleOf(call)!, ParityHookRowChange.ReorderLines);
                break;
            case ParityHookBehavior.AfterTakeLinesOut:
                ChangeRow(RuleOf(call)!, ParityHookRowChange.TakeLinesOut);
                break;
            case ParityHookBehavior.AfterDeleteRowThenEdit:
                var row = RuleOf(call)!;
                await (executeSql ?? throw NotOnOrders(call))(
                    $"DELETE FROM orders WHERE order_id = {row.Row!.Split('/')[1]}"
                );
                ChangeRow(row, ParityHookRowChange.EditAfter);
                break;
        }
    }

    /// <summary>
    /// 除外 blob を書く：payload は <see cref="HookPayload"/> を Stream で、thumb は <see cref="HookThumb"/> を一時ファイルに置いて
    /// ファイル糖衣で（一時ファイルは書いた後に消す）
    /// </summary>
    /// <param name="writeStream">プロパティ名と Stream で書く（context の <c>WriteBinaryColumnAsync</c>）</param>
    /// <param name="writeFile">プロパティ名とファイルのパスで書く（context の <c>WriteBinaryColumnFromFileAsync</c>）</param>
    public static async Task WriteBlobsAsync(
        Func<string, Stream, Task<bool>> writeStream,
        Func<string, string, Task<bool>> writeFile
    )
    {
        using (var source = new MemoryStream(HookPayload))
        {
            await writeStream("Payload", source);
        }

        var path = Path.Combine(Path.GetTempPath(), $"quicker-parity-thumb-{Guid.NewGuid():N}.bin");

        try
        {
            await File.WriteAllBytesAsync(path, HookThumb);
            await writeFile("Thumb", path);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary><see cref="HookPayload"/> を Stream で 1 つのプロパティ名へ書く</summary>
    /// <param name="writeStream">プロパティ名と Stream で書く（context の <c>WriteBinaryColumnAsync</c>）</param>
    /// <param name="propertyName">書く先のプロパティ名</param>
    private static async Task WriteOneAsync(
        Func<string, Stream, Task<bool>> writeStream,
        string propertyName
    )
    {
        using var source = new MemoryStream(HookPayload);
        await writeStream(propertyName, source);
    }

    private static InvalidOperationException NotOnOrders(string call) =>
        new(
            $"The rule that writes through the save hook context applies to orders only, not to {call}."
        );

    private ParityHookBehavior BehaviorOf(string call) =>
        RuleOf(call)?.Behavior ?? ParityHookBehavior.Record;

    /// <summary>
    /// 今の保存の中で、Before が同じ呼び出しを前に受けた回数（受けたことを数えてから返す。<see cref="BeginSave"/> が 0 へ戻す）
    /// </summary>
    /// <param name="call">呼び出し（<c>操作:表/キー</c>）</param>
    private int CallsBefore(string call) => NextKey("before-call:" + call, 0);

    /// <summary>呼び出しに最初に当たった規則（当たらなければ null）</summary>
    /// <param name="call">呼び出し（<c>操作:表/キー</c>）</param>
    private ParityHookRule? RuleOf(string call) => rules.FirstOrDefault(rule => rule.Matches(call));

    private void Record(string phase, string call)
    {
        lock (log)
        {
            log.Add($"{phase}:{call}");
        }
    }
}

/// <summary>保存の結果が報告した、フックが飛ばした操作の 1 つ（<c>型#キー:操作:理由</c> とフックの型の名前）</summary>
/// <param name="Text">型・キー・操作・理由の書式</param>
/// <param name="HookTypeName">飛ばしたフックの型の名前（リモートは運ばないので null）</param>
/// <remarks>
/// <para>
/// 理由は JSON の文字列で書く（null・空・空白・改行を見分ける）。キーは値オブジェクトの中の値・バイト列の 16 進・複合キーの
/// <c>(a,b)</c> で書く。
/// </para>
/// <para>
/// フックの型の名前を <see cref="Text"/> と分けて持つのは、リモートの比べ方の例外（<see cref="ParityStep.SameSkipsExceptRemoteHookType"/>）
/// が名前の欄だけを外せるようにするため。
/// </para>
/// </remarks>
public sealed record ParitySkip(string Text, string? HookTypeName)
{
    /// <summary>1 行の書式（<paramref name="withHook"/> が偽ならフックの型の名前を null として書く）</summary>
    /// <param name="withHook">フックの型の名前を書くか</param>
    public string Format(bool withHook = true) =>
        $"{Text}:{(withHook ? HookTypeName : null) ?? "null"}";

    /// <summary>保存の結果の飛ばした操作を、報告の並びのまま 1 つずつ写す</summary>
    /// <param name="result">保存の結果</param>
    public static IReadOnlyList<ParitySkip> Of(SaveResult result) => [.. result.Skipped.Select(Of)];

    /// <summary>飛ばした操作か断った操作の 1 つを写す</summary>
    /// <param name="skip">操作</param>
    public static ParitySkip Of(SkippedOperation skip) =>
        new(
            Line(skip.EntityTypeName, KeyText(skip.Key), skip.Operation, skip.Reason),
            skip.HookTypeName
        );

    /// <summary>型・キー・操作・理由の書式（<see cref="Text"/>。期待の手が同じ書式で書くのにも使う）</summary>
    /// <param name="entityTypeName">エンティティの型の名前</param>
    /// <param name="keyText">キーの書式</param>
    /// <param name="operation">操作</param>
    /// <param name="reason">理由</param>
    public static string Line(
        string entityTypeName,
        string keyText,
        SaveOperation operation,
        string? reason
    ) =>
        $"{entityTypeName}#{keyText}:{operation}:{System.Text.Json.JsonSerializer.Serialize(reason)}";

    private static string KeyText(object? key) =>
        key switch
        {
            null => "null",
            byte[] bytes => Convert.ToHexString(bytes),
            object?[] parts => $"({string.Join(",", parts.Select(KeyText))})",
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
            _ when key.GetType().GetProperty("Value") is { } value => KeyText(value.GetValue(key)),
            _ => key.ToString() ?? "null",
        };
}

/// <summary>同じ保存先への全機能面のリポジトリ 4 つ</summary>
public sealed record ParityRepositories(
    ICustomerRepository Customers,
    IOrderRepository Orders,
    IOrderLineRepository Lines,
    IContactRepository Contacts,
    ITokenRepository Tokens,
    ITokenUseRepository TokenUses,
    IBlobRepository Blobs,
    IBlobTagRepository BlobTags,
    IMainRegionRepository Regions,
    IMainRegionNoteRepository RegionNotes,
    IEmployeeRepository Employees,
    IDepotRepository Depots,
    IDepotVisitRepository DepotVisits,
    ICustomerNoteRepository CustomerNotes,
    ICustomerProfileRepository CustomerProfiles,
    IAnchorCodeRepository AnchorCodes,
    IAnchorRepository Anchors,
    IFolderRepository Folders,
    IFolderItemRepository FolderItems
);

/// <summary>エンティティ・例外を、実装先に依らない文字列へ整える</summary>
public static class ParityFormat
{
    /// <summary>行のキー（<c>orders/10</c> の形）</summary>
    public static string KeyOf(EntityBaseCore entity) =>
        entity switch
        {
            CustomerEntity c => $"customers/{c.CustomerId?.Value}",
            OrderEntity o => $"orders/{o.OrderId?.Value}",
            OrderLineEntity l => $"order_lines/{l.LineId?.Value}",
            ContactEntity c => $"contacts/{c.ContactId?.Value}",
            EmployeeEntity e => $"employees/{e.Id?.Value}",
            DepotEntity d => $"depots/{d.DepotId?.Value}",
            DepotVisitEntity v => $"depot_visits/{v.VisitId?.Value}",
            CustomerNoteEntity n => $"customer_notes/{n.NoteId?.Value}",
            CustomerProfileEntity p => $"customer_profiles/{p.ProfileId?.Value}",
            AnchorEntity a => $"anchors/{a.AnchorId?.Value}",
            AnchorCodeEntity a => $"anchor_codes/{a.AnchorCode?.Value}",
            FolderEntity f => $"folders/{f.FolderId?.Value}",
            FolderItemEntity i => $"folder_items/{i.FolderItemId?.Value}",
            _ => KeyShapes.KeyOf(entity)
                ?? throw new ArgumentException(entity.GetType().Name, nameof(entity)),
        };

    /// <summary>顧客の列</summary>
    public static string Customer(CustomerEntity c) =>
        $"{KeyOf(c)} name={c.Name?.Value} note={Text(c.Note?.Value)} code={Text(c.Code?.Value)} "
        + $"referrer={Id(c.ReferrerId?.Value)}";

    /// <summary>連絡先の列</summary>
    public static string Contact(ContactEntity c) =>
        $"{KeyOf(c)} label={Text(c.Label?.Value)} owner={Id(c.OwnerId?.Value)} "
        + $"watcher={Id(c.WatcherId?.Value)} backup={Id(c.BackupId?.Value)} "
        + $"fallback={Id(c.FallbackId?.Value)} customer_code={Text(c.CustomerCode?.Value)}";

    /// <summary>社員の列</summary>
    public static string Employee(EmployeeEntity e) =>
        $"{KeyOf(e)} name={e.EmployeeName?.Value} manager={Id(e.ManagerId?.Value)} "
        + $"mentor={Id(e.MentorId?.Value)} successor={Id(e.SuccessorId?.Value)}";

    /// <summary>自分の代替キーを参照する外部キーの表の列</summary>
    public static string Anchor(AnchorEntity a) =>
        $"{KeyOf(a)} code={Text(a.AnchorCode?.Value)} label={Text(a.AnchorLabel?.Value)} "
        + $"near={Text(a.NearCode?.Value)} home={Text(a.HomeCode?.Value)} "
        + $"link={Text(a.LinkCode?.Value)} base={Text(a.BaseCode?.Value)} "
        + $"solo={Text(a.SoloCode?.Value)} pair={Text(a.PairCode?.Value)} tail={Text(a.TailCode?.Value)}";

    /// <summary>拠点の列（複合の外部キーの親）</summary>
    public static string Depot(DepotEntity d) =>
        $"{KeyOf(d)} country={d.DepotCountry?.Value} site={Id(d.DepotSite?.Value)}";

    /// <summary>拠点の訪問の列（複合の外部キーの子）</summary>
    public static string DepotVisit(DepotVisitEntity v) =>
        $"{KeyOf(v)} country={Text(v.VisitCountry?.Value)} site={Id(v.VisitSite?.Value)}";

    /// <summary>顧客のメモの列（グラフ保存の外の子。<paramref name="includeBlob"/> のときだけ除外 blob を含める）</summary>
    public static string CustomerNote(CustomerNoteEntity n, bool includeBlob)
    {
        var text =
            $"{KeyOf(n)} customer={Id(n.CustomerId?.Value)} title={Text(n.NoteTitle?.Value)}";

        return includeBlob ? $"{text} attachment={Hex(n.Attachment?.Value)}" : text;
    }

    /// <summary>顧客のプロフィールの列（顧客の別の表への 1 対 1 の子）</summary>
    public static string CustomerProfile(CustomerProfileEntity p) =>
        $"{KeyOf(p)} customer={Id(p.CustomerId?.Value)} bio={Text(p.Bio?.Value)} tier={Id(p.Tier?.Value)}";

    /// <summary>フォルダーの列（自己参照の外部キー 4 本。<c>vault</c> だけが実際の外部キー）</summary>
    public static string Folder(FolderEntity f) =>
        $"{KeyOf(f)} name={Text(f.FolderName?.Value)} parent={Id(f.ParentFolderId?.Value)} "
        + $"shortcut={Id(f.ShortcutFolderId?.Value)} template={Id(f.TemplateFolderId?.Value)} "
        + $"vault={Id(f.VaultFolderId?.Value)}";

    /// <summary>フォルダーの中身の列（<paramref name="includeBlob"/> のときだけ除外 blob を含める）</summary>
    public static string FolderItem(FolderItemEntity i, bool includeBlob)
    {
        var text =
            $"{KeyOf(i)} caption={Text(i.ItemCaption?.Value)} home={Id(i.HomeFolderId?.Value)} "
            + $"label={Id(i.LabelFolderId?.Value)}";

        return includeBlob
            ? $"{text} scan={Hex(i.Scan?.Value)} digest={Hex(i.ScanDigest?.Value)}"
            : text;
    }

    /// <summary>注文の列（<paramref name="includeBlobs"/> のときだけ除外 blob を含める）</summary>
    public static string Order(OrderEntity o, bool includeBlobs)
    {
        var text =
            $"{KeyOf(o)} customer={o.CustomerId?.Value} amount={Number(o.Amount?.Value)} "
            + $"memo={Text(o.Memo?.Value)} at={Time(o.OrderedAt?.Value)} paid={o.IsPaid?.Value}";

        return includeBlobs
            ? $"{text} payload={Hex(o.Payload?.Value)} thumb={Hex(o.Thumb?.Value)}"
            : text;
    }

    /// <summary>明細の列</summary>
    public static string Line(OrderLineEntity l) =>
        $"{KeyOf(l)} order={l.OrderId?.Value} item={l.Item?.Value} qty={l.Quantity?.Value} "
        + $"discount={Number(l.Discount?.Value)}";

    /// <summary>グラフの行の列（除外 blob は含めない。保存先の行の書式の、除外 blob より前の部分と同じ）</summary>
    /// <param name="entity">行</param>
    public static string Columns(EntityBaseCore entity) =>
        entity switch
        {
            CustomerEntity c => Customer(c),
            OrderEntity o => Order(o, includeBlobs: false),
            OrderLineEntity l => Line(l),
            ContactEntity c => Contact(c),
            EmployeeEntity e => Employee(e),
            DepotEntity d => Depot(d),
            DepotVisitEntity v => DepotVisit(v),
            CustomerNoteEntity n => CustomerNote(n, includeBlob: false),
            CustomerProfileEntity p => CustomerProfile(p),
            FolderEntity f => Folder(f),
            FolderItemEntity i => FolderItem(i, includeBlob: false),
            _ => entity.GetType().Name,
        };

    /// <summary>
    /// 呼び出し側のグラフ（根から子への方向）を、行ごとの RowState・列の値・入っている親参照（名前と行のキー）で整える。除外 blob は含めない
    /// （EF Core の取得は除外列も読むが、それは docs に書いてある違いで、比べたいのは保存先の値のほう）
    /// </summary>
    public static IReadOnlyList<string> Graph(EntityBaseCore root)
    {
        var lines = new List<string>();
        var path = new HashSet<EntityBaseCore>(ReferenceEqualityComparer.Instance);
        Walk(root, 0);

        return lines;

        void Walk(EntityBaseCore entity, int depth)
        {
            // 子の向きに自分の祖先へ戻る輪（EF Core の fix-up が作りうる）は、たどり続けずに 1 行で書く
            if (!path.Add(entity))
            {
                lines.Add($"{new string(' ', depth * 2)}cycle to {KeyOf(entity)}");

                return;
            }

            lines.Add(
                $"{new string(' ', depth * 2)}{entity.RowState} {Columns(entity)}{ParentReferences(entity)}"
            );

            // 子はキーの順に並べる（Include が返す子の並びは、SQL でも ORDER BY が無ければ決まらない。比べたいのは
            // どの子がどの状態で居るかで、並びではない）
            foreach (
                var child in entity
                    .EnumerateCascadeChildren()
                    .OrderBy(c => KeyOf(c).Split('/')[0], StringComparer.Ordinal)
                    .ThenBy(c => int.TryParse(KeyOf(c).Split('/')[1], out var n) ? n : int.MaxValue)
            )
            {
                Walk(child, depth + 1);
            }

            path.Remove(entity);
        }
    }

    /// <summary>入っている親参照（<c> ^Manager=employees/1</c> の形をプロパティ名の順に並べる。どれも空なら空文字列）</summary>
    /// <remarks>EF Core の fix-up が、読んでいない親や保存した行どうしをつないだまま返すと、ここに実装先の違いとして出る。</remarks>
    private static string ParentReferences(EntityBaseCore entity) =>
        string.Concat(
            Navigations(entity)
                .Where(navigation => navigation.IsParent)
                .SelectMany(navigation =>
                    navigation.Rows.Select(row => $" ^{navigation.Name}={KeyOf(row)}")
                )
        );

    /// <summary>行のナビゲーション（名前の順）と、いま入っている行（キーの順。空なら 0 行）</summary>
    public static IEnumerable<(
        string Name,
        bool IsParent,
        IReadOnlyList<EntityBaseCore> Rows
    )> Navigations(EntityBaseCore entity) =>
        entity
            .GetType()
            .GetProperties()
            .Select(property =>
                (
                    Property: property,
                    Reference: (NavigationReferenceAttribute?)
                        Attribute.GetCustomAttribute(property, typeof(NavigationReferenceAttribute))
                )
            )
            .Where(navigation => navigation.Reference is not null)
            .OrderBy(navigation => navigation.Property.Name, StringComparer.Ordinal)
            .Select(navigation =>
                (
                    navigation.Property.Name,
                    navigation.Reference!.IsParentReference,
                    (IReadOnlyList<EntityBaseCore>)(
                        navigation.Property.GetValue(entity) switch
                        {
                            null => [],
                            EntityBaseCore row => [row],
                            IEnumerable<EntityBaseCore> rows =>
                            [
                                .. rows.OrderBy(KeyOf, StringComparer.Ordinal),
                            ],
                            var other => throw new InvalidOperationException(other.GetType().Name),
                        }
                    )
                )
            );

    /// <summary>
    /// 例外を、型・保存の競合の理由・引数名で整える（文言は比べない。リモートの <c>RemoteRepositoryException</c> は
    /// HTTP の状態を添える）。保存先が制約で断った例外は、実装先に依らず <c>throws store-rejected</c> にまとめる
    /// </summary>
    /// <remarks>
    /// 制約違反（主キー・一意制約・外部キー・NOT NULL）の例外の型は実装先ごとに違い、どれも docs に書いてある：
    /// SQLite の <c>SqliteException</c>（エラーコード 19）、EF Core はそれを包んだ <c>DbUpdateException</c>、インメモリは
    /// 「a real database would raise」と添えた <c>InvalidOperationException</c>、リモートは詳細を隠した 500
    /// （このテストのサーバーは QuickER 版の SQLite なので、500 になるのはサーバー側の制約違反）。比べたいのは「断ったか」で、
    /// 型の違いではない。
    /// </remarks>
    public static string Exception(Exception ex)
    {
        if (IsStoreRejection(ex))
        {
            return "throws store-rejected";
        }

        // 取り消しの例外の型（OperationCanceledException か、その派生の TaskCanceledException）は、取り消しに気付いた場所で
        // 決まる。比べたいのは「取り消したか」で、型の違いではない
        if (ex is OperationCanceledException)
        {
            return "throws canceled";
        }

        var builder = new StringBuilder("throws ").Append(ex.GetType().Name);
        switch (ex)
        {
            case SaveConflictException conflict:
                builder
                    .Append(" reason=")
                    .Append(conflict.Reason)
                    .Append(" key=")
                    .Append(conflict.Key);
                break;
            case ArgumentException argument:
                builder.Append(" param=").Append(argument.ParamName);
                break;
            case RemoteRepositoryException remote:
                builder.Append(" status=").Append((int?)remote.StatusCode);
                break;
        }

        return builder.ToString();
    }

    /// <summary>保存先が制約で断った例外か（<see cref="Exception(System.Exception)"/> の remarks を参照）</summary>
    private static bool IsStoreRejection(Exception ex)
    {
        for (Exception? current = ex; current is not null; current = current.InnerException)
        {
            if (current is Microsoft.Data.Sqlite.SqliteException { SqliteErrorCode: 19 })
            {
                return true;
            }
        }

        return ex switch
        {
            InvalidOperationException
                when ex.Message.Contains("a real database would raise", StringComparison.Ordinal) =>
                true,
            RemoteRepositoryException { StatusCode: 500 } => true,
            _ => false,
        };
    }

    internal static string Text(string? value) => value is null ? "null" : $"'{value}'";

    private static string Id(int? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "null";

    internal static string Number(decimal? value) =>
        value?.ToString("0.############################", CultureInfo.InvariantCulture) ?? "null";

    private static string Time(DateTime? value) =>
        value?.ToString("yyyy-MM-ddTHH:mm:ss.fffffff", CultureInfo.InvariantCulture) ?? "null";

    private static string Hex(byte[]? value) =>
        value is null ? "null"
        : value.Length == 0 ? "empty"
        : Convert.ToHexString(value);
}
