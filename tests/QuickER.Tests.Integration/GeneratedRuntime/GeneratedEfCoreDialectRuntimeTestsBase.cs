using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using QuickER.Tests.GeneratedPortableFixture;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 方言非依存の生成物（EF Core 版 <see cref="QuickErDbContext"/> + <c>EfCore{Entity}Repository</c> + VO 翻訳プラグイン）が
/// 実 PostgreSQL / MySQL / Oracle（Testcontainers）で動くことを証明する共通シナリオの基底
/// </summary>
/// <remarks>
/// <para>
/// SQL Server 上で証明済みのパリティスイートと同じ骨子を、方言可搬フィクスチャ
/// （<see cref="PortableFixtureDefinition"/>・rowversion なし・int/string/decimal のみ）で流す。
/// リポジトリ・エグゼキュータは実運用と同じ DI 経路（<c>AddGeneratedEfCoreRepositories</c> →
/// 方言の <c>UseNpgsql/UseMySQL/UseOracle</c>）で解決する。
/// </para>
/// <para>
/// スキーマはその方言の QuickER DdlGenerator が生成した DDL をコンテナに流して用意する。生 SQL は
/// 利用者が方言ごとに書く前提のため、識別子引用（<see cref="Quote"/>）とプレースホルダ（<see cref="Param"/>）を
/// 派生が方言に合わせて与える。
/// </para>
/// </remarks>
public abstract class GeneratedEfCoreDialectRuntimeTestsBase
{
    /// <summary>テスト全体で使うキャンセルトークン</summary>
    protected static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    // --- 派生クラスが与える方言固有の要素 ---

    /// <summary>顧客リポジトリを DI から解決する</summary>
    protected abstract ICustomerRepository CreateCustomerRepository();

    /// <summary>注文リポジトリを DI から解決する</summary>
    protected abstract IOrderRepository CreateOrderRepository();

    /// <summary>エンティティ非依存の生 SQL 実行器を DI から解決する</summary>
    protected abstract ISqlExecutor CreateSqlExecutor();

    /// <summary>スキーマを初期化し、方言の DdlGenerator が生成した DDL でテーブルを作成する</summary>
    protected abstract Task ResetAndCreateSchemaAsync();

    /// <summary>識別子（テーブル名・列名）を方言の規則で引用する</summary>
    protected abstract string Quote(string identifier);

    /// <summary>パラメータ名を方言のプレースホルダ表記へ変換する（@名 / :名）</summary>
    protected abstract string Param(string name);

    // --- エンティティ組み立てヘルパー ---

    /// <summary>指定 ID の顧客エンティティを組み立てる（VO は Create で検証生成）</summary>
    protected static CustomerEntity NewCustomer(int id, string name, decimal? balance = null) =>
        new()
        {
            CustomerId = CustomerIdValue.Create(id),
            Name = NameValue.Create(name),
            Balance = balance is null ? null : BalanceValue.Create(balance.Value),
        };

    /// <summary>指定 ID の注文エンティティを組み立てる</summary>
    protected static OrderEntity NewOrder(
        int orderId,
        int customerId,
        decimal amount,
        string? memo
    ) =>
        new()
        {
            OrderId = OrderIdValue.Create(orderId),
            CustomerId = CustomerIdValue.Create(customerId),
            Amount = AmountValue.Create(amount),
            Memo = memo is null ? null : MemoValue.Create(memo),
        };

    // ==================== 共通シナリオ ====================

    /// <summary>1. CRUD 往復（VO 込み）: Insert→GetById→Update→Delete で値・VO が正しく復元される</summary>
    [Fact(DisplayName = "[Dialect] 1: CRUD 往復（VO 込み）で値と VO が正しく復元される")]
    public async Task Crud_RoundTrips_WithValueObjects()
    {
        await ResetAndCreateSchemaAsync();

        var repo = CreateCustomerRepository();

        await repo.InsertAsync(NewCustomer(1, "Alice", balance: 123.45m), Ct);

        var loaded = await repo.GetByIdAsync(CustomerIdValue.Create(1), Ct);
        loaded.Should().NotBeNull();
        loaded!.CustomerId.Value.Should().Be(1);
        loaded.Name.Value.Should().Be("Alice");
        loaded.Balance.Should().NotBeNull();
        loaded.Balance!.Value.Should().Be(123.45m);

        loaded.Name = NameValue.Create("Alice Updated");
        loaded.Balance = null;
        (await repo.UpdateAsync(loaded, cancellationToken: Ct)).Should().BeTrue();

        var reloaded = await repo.GetByIdAsync(CustomerIdValue.Create(1), Ct);
        reloaded!.Name.Value.Should().Be("Alice Updated");
        reloaded.Balance.Should().BeNull("NULL 許容の decimal 列を null 更新したため");

        (await repo.DeleteAsync(CustomerIdValue.Create(1), Ct)).Should().BeTrue();
        (await repo.GetByIdAsync(CustomerIdValue.Create(1), Ct)).Should().BeNull();
    }

    /// <summary>
    /// 2. 式木クエリ（VO の Contains・.Value 比較を含む）: 翻訳プラグインが方言横断で正しい行を返す。
    /// LIKE のワイルドカード（% _）のリテラル一致（エスケープ）も検証する
    /// </summary>
    [Fact(
        DisplayName = "[Dialect] 2: 式木クエリ（VO の Contains・.Value 比較・% _ エスケープ）が正しい行を返す"
    )]
    public async Task Where_ValueObjectPredicates_TranslateAcrossDialects()
    {
        await ResetAndCreateSchemaAsync();

        var repo = CreateCustomerRepository();
        await repo.InsertAsync(NewCustomer(1, "Alice", balance: 100m), Ct);
        await repo.InsertAsync(NewCustomer(2, "Bob", balance: 200m), Ct);
        await repo.InsertAsync(NewCustomer(3, "Alicia", balance: 300m), Ct);
        await repo.InsertAsync(NewCustomer(4, "50%OFF"), Ct);
        await repo.InsertAsync(NewCustomer(5, "A_B"), Ct);
        await repo.InsertAsync(NewCustomer(6, "AxB"), Ct);

        // (a) 文字列 VO の Contains → LIKE '%...%'
        var likeAli = await repo.Query().Where(c => c.Name.Contains("Ali")).ToListAsync(Ct);
        likeAli.Select(c => c.CustomerId.Value).Should().BeEquivalentTo([1, 3]);

        // (b) % のリテラル一致（エスケープ）: ワイルドカード扱いだと余計な行まで一致してしまう
        var percent = await repo.Query().Where(c => c.Name.Contains("0%")).ToListAsync(Ct);
        percent.Select(c => c.CustomerId.Value).Should().BeEquivalentTo([4]);

        // (c) _ のリテラル一致（エスケープ）: 未エスケープの LIKE '%A_B%' は AxB(6) にも一致してしまう
        var underscore = await repo.Query().Where(c => c.Name.Contains("A_B")).ToListAsync(Ct);
        underscore.Select(c => c.CustomerId.Value).Should().BeEquivalentTo([5]);

        // (d) 変数パターン（パラメータ束縛の経路でも同じエスケープ規則が効く）
        var keyword = "0%";
        var byVariable = await repo.Query().Where(c => c.Name.Contains(keyword)).ToListAsync(Ct);
        byVariable.Select(c => c.CustomerId.Value).Should().BeEquivalentTo([4]);

        // (e) VO の .Value を開いた等値比較（string VO）
        var byValue = await repo.Query().Where(c => c.Name.Value == "Bob").ToListAsync(Ct);
        byValue.Select(c => c.CustomerId.Value).Should().BeEquivalentTo([2]);

        // (f) VO の .Value を開いた数値比較（decimal VO・NULL 行は不一致のまま）
        var byBalance = await repo.Query().Where(c => c.Balance!.Value >= 150m).ToListAsync(Ct);
        byBalance.Select(c => c.CustomerId.Value).Should().BeEquivalentTo([2, 3]);

        // (g) VO 引数のオーバーロード（TSelf）: 素値へ開いて部分一致
        var byVo = await repo.Query()
            .Where(c => c.Name.Contains(NameValue.Create("lic")))
            .ToListAsync(Ct);
        byVo.Select(c => c.CustomerId.Value).Should().BeEquivalentTo([1, 3]);
    }

    /// <summary>
    /// 2c. 空文字列の Contains: C# の <c>string.Contains("")</c> と同じく全行に一致し、その否定は 0 行になる
    /// </summary>
    /// <remarks>
    /// Oracle は空文字列のパラメータを NULL として扱うが、NULL の連結は残りの文字列になるので、パターンは
    /// <c>'%' || NULL || '%'</c>＝<c>'%%'</c> になり全行に一致する（ほかの方言は空文字列のまま <c>'%%'</c>）。
    /// 空文字列のこの挙動を固定するテストで、Oracle の翻訳器が null のパターンに添える <c>IS NOT NULL</c> の
    /// ガードではない（null かどうかは EF Core が C# の値で判断するので、空文字列では <c>IS NOT NULL</c> が SQL から消え、
    /// 添えても外しても結果が変わらない）。そのガードは Oracle の派生の「null のパターン」のケース。
    /// </remarks>
    [Fact(DisplayName = "[Dialect] 2c: 空文字列の Contains は全行に一致し、その否定は 0 行になる")]
    public async Task Where_ContainsEmptyString_MatchesEveryRow()
    {
        await ResetAndCreateSchemaAsync();

        var repo = CreateCustomerRepository();
        await repo.InsertAsync(NewCustomer(1, "Alice"), Ct);
        await repo.InsertAsync(NewCustomer(2, "Bob"), Ct);

        var empty = "";
        var contains = await repo.Query().Where(c => c.Name.Contains(empty)).ToListAsync(Ct);
        contains.Select(c => c.CustomerId.Value).Should().BeEquivalentTo([1, 2]);

        var notContains = await repo.Query().Where(c => !c.Name.Contains(empty)).ToListAsync(Ct);
        notContains.Should().BeEmpty();
    }

    /// <summary>
    /// 2b. LIKE の <c>[</c> を含む Contains（予見リスク: SQL Server は文字クラス開始のためエスケープ必須。
    /// Oracle は非ワイルドカードのエスケープを ORA-01424 で拒否する）。方言横断でリテラル一致することを検証する
    /// </summary>
    [Fact(DisplayName = "[Dialect] 2b: LIKE の [ を含む Contains が方言横断でリテラル一致する")]
    public async Task Where_Contains_LeftBracket_LiteralMatch()
    {
        await ResetAndCreateSchemaAsync();

        var repo = CreateCustomerRepository();
        await repo.InsertAsync(NewCustomer(1, "a[b]c"), Ct);
        await repo.InsertAsync(NewCustomer(2, "abc"), Ct);
        await repo.InsertAsync(NewCustomer(3, "x[y"), Ct);

        // "[b]" を含む行のみ一致すべき（SQL Server で未エスケープだと [b] が文字クラスになり誤一致する）
        var bracket = await repo.Query().Where(c => c.Name.Contains("[b]")).ToListAsync(Ct);
        bracket.Select(c => c.CustomerId.Value).Should().BeEquivalentTo([1]);

        // 変数パターン経路でも同じ
        var pattern = "[y";
        var byVariable = await repo.Query().Where(c => c.Name.Contains(pattern)).ToListAsync(Ct);
        byVariable.Select(c => c.CustomerId.Value).Should().BeEquivalentTo([3]);
    }

    /// <summary>3. Include グラフロード: 親→子コレクション・子→親参照の Include 復元</summary>
    [Fact(DisplayName = "[Dialect] 3: Include（親→子コレクション・子→親参照）が正しく復元される")]
    public async Task Include_LoadsNavigations()
    {
        await ResetAndCreateSchemaAsync();

        var customers = CreateCustomerRepository();
        var orders = CreateOrderRepository();

        await customers.InsertAsync(NewCustomer(1, "Alice"), Ct);
        await orders.InsertAsync(NewOrder(10, 1, 10m, "a"), Ct);
        await orders.InsertAsync(NewOrder(11, 1, 20m, "b"), Ct);

        var customer = await customers
            .Query()
            .Where(c => c.CustomerId == CustomerIdValue.Create(1))
            .Include(c => c.Orders)
            .FirstOrDefaultAsync(Ct);
        customer.Should().NotBeNull();
        customer!.Orders.Select(o => o.OrderId.Value).Should().BeEquivalentTo([10, 11]);

        var order = await orders
            .Query()
            .Where(o => o.OrderId == OrderIdValue.Create(10))
            .Include(o => o.Customer)
            .FirstOrDefaultAsync(Ct);
        order.Should().NotBeNull();
        order!.Customer.Should().NotBeNull();
        order.Customer.CustomerId.Value.Should().Be(1);
        order.Customer.Name.Value.Should().Be("Alice");
    }

    /// <summary>4. SaveAsync のグラフ保存（追加・更新・削除混在）: 再取得結果が一致する</summary>
    [Fact(
        DisplayName = "[Dialect] 4: SaveAsync のグラフ保存（追加・更新・削除混在）が再取得で一致する"
    )]
    public async Task SaveAsync_PersistsMixedGraph()
    {
        await ResetAndCreateSchemaAsync();

        var customers = CreateCustomerRepository();
        var orders = CreateOrderRepository();

        // まず親＋子 2 件を追加保存する
        var customer = NewCustomer(1, "Alice");
        customer.MarkAdded();
        var order10 = NewOrder(10, 1, 10m, null);
        order10.MarkAdded();
        var order11 = NewOrder(11, 1, 20m, null);
        order11.MarkAdded();
        customer.Orders.Add(order10);
        customer.Orders.Add(order11);

        (await customers.SaveAsync(customer, cancellationToken: Ct))
            .Count.Should()
            .Be(3, "親 1 件＋子 2 件が挿入される");

        // 再取得（Include）で親子が一致する
        var reloaded = await customers
            .Query()
            .Where(c => c.CustomerId == CustomerIdValue.Create(1))
            .Include(c => c.Orders)
            .FirstOrDefaultAsync(Ct);
        reloaded.Should().NotBeNull();
        reloaded!.Orders.Select(o => o.OrderId.Value).Should().BeEquivalentTo([10, 11]);

        // 追加・更新・削除の混在グラフを 1 回の SaveAsync で保存する
        reloaded.Name = NameValue.Create("Alice Updated");
        reloaded.MarkUpdated();
        var order10Reloaded = reloaded.Orders.Single(o => o.OrderId.Value == 10);
        order10Reloaded.MarkRemoved();
        var order12 = NewOrder(12, 1, 30m, null);
        order12.MarkAdded();
        reloaded.Orders.Add(order12);

        // 更新 1（親）＋削除 1（子10）＋追加 1（子12）＝ 3 行
        (await customers.SaveAsync(reloaded, cancellationToken: Ct))
            .Count.Should()
            .Be(3, "親の更新 1＋子の削除 1＋子の追加 1");

        var finalCustomer = await customers
            .Query()
            .Where(c => c.CustomerId == CustomerIdValue.Create(1))
            .Include(c => c.Orders)
            .FirstOrDefaultAsync(Ct);
        finalCustomer!.Name.Value.Should().Be("Alice Updated");
        finalCustomer.Orders.Select(o => o.OrderId.Value).Should().BeEquivalentTo([11, 12]);
    }

    /// <summary>同じキーの置き換えの既知の失敗（変わった列を書かず、断らずに 0 行を返す）</summary>
    private static readonly KnownCaseLedger ReplaceSameKeyLedger = new(
        nameof(GeneratedEfCoreDialectRuntimeTestsBase),
        [
            .. new[]
            {
                nameof(DialectPortabilityEfCoreSqliteRuntimeTests),
                nameof(DialectPortabilityEfCorePostgreSqlRuntimeTests),
                nameof(DialectPortabilityEfCoreMySqlRuntimeTests),
                nameof(DialectPortabilityEfCoreOracleRuntimeTests),
            }.Select(dialect =>
                KnownCaseLedger.Case(
                    $"{dialect}/changed-first",
                    "EFG-17",
                    "グラフ保存の作り直しの区切り 3",
                    "rows=0 name=Alice balance=100"
                )
            ),
        ]
    );

    /// <summary>9. 同じキーの置き換え: 消す行の手元の値を先に新しい行と同じ値へ変えても、新しい行の値が残る</summary>
    /// <remarks>
    /// 列と根の並びの全部の組は、SQLite の系統のシナリオ <c>graph-replace-same-key-*</c> が持つ。EF Core は削除と挿入を 1 つの UPDATE に
    /// 畳むので、件数は 1 になる。
    /// </remarks>
    [Theory(
        DisplayName = "[Dialect] 9: 消す行と同じキーの新しい行を足す保存は、消す行の手元の値に依らず新しい行の値を残す"
    )]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SaveAsync_ReplaceSameKey_KeepsNewValues(bool changedFirst)
    {
        await ResetAndCreateSchemaAsync();

        var customers = CreateCustomerRepository();
        await customers.InsertAsync(NewCustomer(1, "Alice", balance: 100m), Ct);
        var removed = (await customers.GetByIdAsync(CustomerIdValue.Create(1), Ct))!;

        if (changedFirst)
        {
            removed.Name = NameValue.Create("Bob");
            removed.Balance = BalanceValue.Create(200m);
        }

        removed.MarkRemoved();
        var added = NewCustomer(1, "Bob", balance: 200m);
        added.MarkAdded();

        var saved = await customers.SaveAsync([removed, added], cancellationToken: Ct);

        var stored = await customers.GetByIdAsync(CustomerIdValue.Create(1), Ct);
        var answer = FormattableString.Invariant(
            $"rows={saved.Count} name={stored?.Name} balance={stored?.Balance?.Value:0}"
        );
        ReplaceSameKeyLedger.Run(
            $"{GetType().Name}/{(changedFirst ? "changed-first" : "as-stored")}",
            () => answer.Should().Be("rows=1 name=Bob balance=200")
        );
    }

    /// <summary>5. ExecuteDeleteAsync（cascadeDelete=true）: 子を持つ親を子ごとアプリ削除し、件数と最終状態が一致する</summary>
    [Fact(
        DisplayName = "[Dialect] 5: ExecuteDeleteAsync（cascadeDelete=true）で子ごと削除し件数が一致する"
    )]
    public async Task ExecuteDelete_Cascade_DeletesChildrenAndParent()
    {
        await ResetAndCreateSchemaAsync();

        var customers = CreateCustomerRepository();
        var orders = CreateOrderRepository();

        await customers.InsertAsync(NewCustomer(1, "Alice"), Ct);
        await orders.InsertAsync(NewOrder(10, 1, 10m, null), Ct);
        await orders.InsertAsync(NewOrder(11, 1, 20m, null), Ct);

        var deleted = await customers
            .Query()
            .Where(c => c.CustomerId == CustomerIdValue.Create(1))
            .ExecuteDeleteAsync(cascadeDelete: true, cancellationToken: Ct);
        deleted.Should().Be(3, "子 2 件＋親 1 件をアプリが明示削除する");

        (await customers.GetAllAsync(Ct)).Should().BeEmpty();
        (await orders.GetAllAsync(Ct)).Should().BeEmpty();
    }

    /// <summary>7. SqlExecutor.QueryBySqlAsync&lt;TEntity&gt;（厳密全列マップ・VO 復元・匿名パラメータ）</summary>
    [Fact(
        DisplayName = "[Dialect] 7: SqlExecutor.QueryBySqlAsync<TEntity>（厳密全列・VO 復元・匿名パラメータ）"
    )]
    public async Task SqlExecutor_QueryBySql_MapsEntity()
    {
        await ResetAndCreateSchemaAsync();

        var repo = CreateCustomerRepository();
        await repo.InsertAsync(NewCustomer(1, "Alice", balance: 100m), Ct);
        await repo.InsertAsync(NewCustomer(2, "Bob", balance: 200m), Ct);

        var executor = CreateSqlExecutor();
        var customers = Quote("customers");
        var customerId = Quote("customer_id");

        var entities = await executor.QueryBySqlAsync<CustomerEntity>(
            $"SELECT * FROM {customers} WHERE {customerId} = {Param("id")}",
            new { id = 1 },
            Ct
        );
        var alice = entities.Should().ContainSingle().Subject;
        alice.CustomerId.Value.Should().Be(1);
        alice.Name.Value.Should().Be("Alice");
        alice.Balance!.Value.Should().Be(100m);
        alice.RowState.Should().Be(RowState.Unchanged);
    }

    // --- 利用者の監査のトリガー（方言ごとの DDL を派生が与える） ---

    /// <summary>監査の表（列 <c>entry</c> に「表:操作の頭文字:キー」を 1 行ずつ書く）を作る文</summary>
    protected abstract string UserAuditTableDdl { get; }

    /// <summary>表の挿入・更新・削除で、行ごとに監査の表へ 1 行書くトリガーを張る文（1 文ずつ流す）</summary>
    protected abstract IEnumerable<string> UserAuditTriggerDdl(string table, string key);

    /// <summary>監査の表の <c>entry</c> を値の順（序数）に「,」でつないだ 1 つの値を返す文</summary>
    protected abstract string UserAuditReadSql { get; }

    /// <summary>監査の表とトリガーを作る文を 1 つ流す（既定は生 SQL の実行器）</summary>
    protected virtual Task ExecuteUserTriggerDdlAsync(string statement) =>
        CreateSqlExecutor().ExecuteSqlAsync(statement, cancellationToken: Ct);

    /// <summary>
    /// 8. 利用者の監査のトリガー（行ごとに監査の表へ 1 行書く）のある表へ、直接の CRUD・グラフ保存・カスケードの一括削除を流し、
    /// 戻り値がトリガーの書いた行を数えないことと、トリガーが行ごとに 1 回動くことを確かめる
    /// </summary>
    /// <remarks>
    /// <para>
    /// 区切り db-triggers のトリガーの世界の、EF Core の可搬の生成物の水準。トリガーの DDL は利用者が方言ごとに書くので、
    /// 派生が <see cref="UserAuditTableDdl"/>・<see cref="UserAuditTriggerDdl"/>・<see cref="UserAuditReadSql"/> で与え、
    /// 生 SQL の実行器（<see cref="CreateSqlExecutor"/>）で流す。SQL Server の系統は、製品が分岐する所（版の読み戻し・
    /// <c>@@ROWCOUNT</c>）を持つので、実装先どうしの一致（<c>BackendParitySqlServerRuntimeTests</c> のケース
    /// <c>user-trigger-sqlserver-*</c>）が受け持つ。
    /// </para>
    /// <para>
    /// カスケードの一括削除は子孫から自分で消す（<c>src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md</c>
    /// 「カスケードの ExecuteDeleteAsync」）ので、DB の外部キーのカスケードがトリガーを動かさない方言（MySQL）でも、
    /// 子の削除のトリガーが動く。
    /// </para>
    /// </remarks>
    [Fact(
        DisplayName = "[Dialect] 8: 監査のトリガーのある表への CRUD・グラフ保存・一括削除の件数がトリガーの行を数えない"
    )]
    public async Task UserAuditTriggers_DoNotChangeCounts()
    {
        await ResetAndCreateSchemaAsync();

        var sql = CreateSqlExecutor();
        await ExecuteUserTriggerDdlAsync(UserAuditTableDdl);

        foreach (var (table, key) in new[] { ("customers", "customer_id"), ("orders", "order_id") })
        {
            foreach (var statement in UserAuditTriggerDdl(table, key))
            {
                await ExecuteUserTriggerDdlAsync(statement);
            }
        }

        var customers = CreateCustomerRepository();
        var orders = CreateOrderRepository();

        await customers.InsertAsync(NewCustomer(1, "Alice"), Ct);
        await orders.InsertAsync(NewOrder(10, 1, 10m, null), Ct);
        await orders.InsertAsync(NewOrder(11, 1, 20m, null), Ct);

        var order10 = await orders.GetByIdAsync(OrderIdValue.Create(10), Ct);
        order10!.Memo = MemoValue.Create("edited");
        (await orders.UpdateAsync(order10, cancellationToken: Ct)).Should().BeTrue();
        (await orders.DeleteAsync(OrderIdValue.Create(11), Ct)).Should().BeTrue();
        (await orders.DeleteAsync(OrderIdValue.Create(99), Ct)).Should().BeFalse();

        var customer = await customers
            .Query()
            .Where(c => c.CustomerId == CustomerIdValue.Create(1))
            .Include(c => c.Orders)
            .FirstOrDefaultAsync(Ct);
        customer!.Name = NameValue.Create("Alice Updated");
        customer.MarkUpdated();
        var order12 = NewOrder(12, 1, 30m, null);
        order12.MarkAdded();
        customer.Orders.Add(order12);
        (await customers.SaveAsync(customer, cancellationToken: Ct))
            .Count.Should()
            .Be(2, "親の更新 1＋子の追加 1（トリガーの書いた行は数えない）");

        (
            await customers
                .Query()
                .Where(c => c.CustomerId == CustomerIdValue.Create(1))
                .ExecuteDeleteAsync(cascadeDelete: true, cancellationToken: Ct)
        )
            .Should()
            .Be(3, "子 2 件＋親 1 件（トリガーの書いた行は数えない）");

        var audit = await sql.ExecuteScalarSqlAsync<string>(
            UserAuditReadSql,
            cancellationToken: Ct
        );
        audit
            .Should()
            .Be(
                "customers:D:1,customers:I:1,customers:U:1,orders:D:10,orders:D:11,orders:D:12,"
                    + "orders:I:10,orders:I:11,orders:I:12,orders:U:10",
                "トリガーは書いた行ごとに 1 回動く"
            );
    }
}
