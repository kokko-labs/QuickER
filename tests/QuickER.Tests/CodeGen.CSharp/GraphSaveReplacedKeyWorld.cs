using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using QuickER.Runtime;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>置き換える親</summary>
[Table("carts")]
internal sealed class CartEntity : EntityBaseCore
{
    [Key]
    [Column("cart_id")]
    public int CartId { get; set; }

    [Column("label")]
    public string Label { get; set; } = "";

    [NavigationReference("carts", "cart_id", "items", "cart_id", true, true, false)]
    public List<ItemEntity> Items { get; set; } = [];
}

/// <summary>置き換える親の子</summary>
[Table("items")]
[UniqueConstraint(nameof(Label), Name = "UQ_items_label")]
internal sealed class ItemEntity : EntityBaseCore
{
    [Key]
    [Column("item_id")]
    public int ItemId { get; set; }

    [Column("cart_id")]
    public int? CartId { get; set; }

    [Column("label")]
    public string Label { get; set; } = "";

    [NavigationReference("carts", "cart_id", "items", "cart_id", false, false, true)]
    public CartEntity? Cart { get; set; }
}

/// <summary>同じ主キーの親を消して足し直す保存の 1 組</summary>
/// <param name="Rule">子の外部キーの規則</param>
/// <param name="Child">足した親に付けた子の印（新しい子のほかは、保存の前から DB にある）</param>
/// <param name="DeletedFirst">消す親を、足す親より先に並べるか</param>
/// <param name="RefersToParent">子が、足した親への参照も持つか（EF Core は外部キーの値と別に、この参照も読む）</param>
internal sealed record ReplacedKeyCase(
    GridForeignKeyRule Rule,
    RowState Child,
    bool DeletedFirst,
    bool RefersToParent = false
)
{
    /// <summary>規則 × 子の印 × 並び × 親への参照の全部</summary>
    public static IReadOnlyList<ReplacedKeyCase> All { get; } =
    [
        .. from rule in new[]
        {
            GridForeignKeyRule.NoAction,
            GridForeignKeyRule.Cascade,
            GridForeignKeyRule.SetNull,
        }
        from child in new[] { RowState.Unchanged, RowState.Updated, RowState.Added }
        from deletedFirst in new[] { true, false }
        from refersToParent in new[] { false, true }
        select new ReplacedKeyCase(rule, child, deletedFirst, refersToParent),
    ];

    /// <summary>子が、保存の前から DB にあるか</summary>
    public bool IsChildStored => Child != RowState.Added;

    /// <summary>保存の前の行を入れる文</summary>
    public string SeedSql =>
        "INSERT INTO carts VALUES (1, 'old')"
        + (IsChildStored ? "; INSERT INTO items VALUES (5, 1, 'stored')" : "");

    /// <summary>足した親に付ける子を作る</summary>
    public ItemEntity NewChild() =>
        new()
        {
            ItemId = 5,
            CartId = 1,
            Label = Child == RowState.Unchanged ? "stored" : "written",
            RowState = Child,
        };

    /// <summary>保存する親を、組の並びで作る</summary>
    public IReadOnlyList<CartEntity> Roots(ItemEntity child)
    {
        var deleted = new CartEntity
        {
            CartId = 1,
            Label = "old",
            RowState = RowState.Removed,
        };
        var added = new CartEntity
        {
            CartId = 1,
            Label = "new",
            Items = [child],
            RowState = RowState.Added,
        };
        child.Cart = RefersToParent ? added : null;
        return DeletedFirst ? [deleted, added] : [added, deleted];
    }

    public override string ToString() =>
        $"{Rule}・子 {Child}・{(DeletedFirst ? "消す親が先" : "足す親が先")}{(RefersToParent ? "・親への参照あり" : "")}";
}

/// <summary>置き換えの組の、実装先ごとの答え（件数・子の印・残る行）</summary>
/// <param name="Ado">QuickER 版（SQLite と SQL Server で同じ）</param>
/// <param name="Remote">サーバーが QuickER 版のリモート</param>
/// <param name="InMemory">インメモリ</param>
/// <param name="EfCore">EF Core 版（SQLite と SQL Server で同じ）</param>
internal sealed record ReplacedKeyAnswer(string Ado, string Remote, string InMemory, string EfCore)
{
    /// <summary>子が親への参照を持たない組の答え</summary>
    private static readonly IReadOnlyDictionary<
        ReplacedKeyCase,
        ReplacedKeyAnswer
    > WithoutReference = new Dictionary<ReplacedKeyCase, ReplacedKeyAnswer>
    {
        [new(GridForeignKeyRule.Cascade, RowState.Added, false)] = new(
            "3 件・子は Unchanged [1=new 5=written@1]",
            "3 件・子は Unchanged [1=new 5=written@1]",
            "3 件・子は Unchanged [1=new 5=written@1]",
            "2 件・子は Unchanged [1=new 5=written@1]"
        ),
        [new(GridForeignKeyRule.Cascade, RowState.Added, true)] = new(
            "3 件・子は Unchanged [1=new 5=written@1]",
            "3 件・子は Unchanged [1=new 5=written@1]",
            "3 件・子は Unchanged [1=new 5=written@1]",
            "2 件・子は Unchanged [1=new 5=written@1]"
        ),
        [new(GridForeignKeyRule.Cascade, RowState.Unchanged, false)] = new(
            "2 件・子は Unchanged [1=new]",
            "2 件・子は Unchanged [1=new]",
            "2 件・子は Unchanged [1=new 5=stored@1]",
            "2 件・子は Unchanged [1=new]"
        ),
        [new(GridForeignKeyRule.Cascade, RowState.Unchanged, true)] = new(
            "2 件・子は Unchanged [1=new]",
            "2 件・子は Unchanged [1=new]",
            "2 件・子は Unchanged [1=new 5=stored@1]",
            "2 件・子は Unchanged [1=new]"
        ),
        [new(GridForeignKeyRule.Cascade, RowState.Updated, false)] = new(
            "conflict-NotFound [1=old 5=stored@1]",
            "conflict-NotFound [1=old 5=stored@1]",
            "3 件・子は Unchanged [1=new 5=written@1]",
            "2 件・子は Unchanged [1=new]"
        ),
        [new(GridForeignKeyRule.Cascade, RowState.Updated, true)] = new(
            "conflict-NotFound [1=old 5=stored@1]",
            "conflict-NotFound [1=old 5=stored@1]",
            "3 件・子は Unchanged [1=new 5=written@1]",
            "2 件・子は Unchanged [1=new]"
        ),
        [new(GridForeignKeyRule.NoAction, RowState.Added, false)] = new(
            "3 件・子は Unchanged [1=new 5=written@1]",
            "3 件・子は Unchanged [1=new 5=written@1]",
            "3 件・子は Unchanged [1=new 5=written@1]",
            "2 件・子は Unchanged [1=new 5=written@1]"
        ),
        [new(GridForeignKeyRule.NoAction, RowState.Added, true)] = new(
            "3 件・子は Unchanged [1=new 5=written@1]",
            "3 件・子は Unchanged [1=new 5=written@1]",
            "3 件・子は Unchanged [1=new 5=written@1]",
            "2 件・子は Unchanged [1=new 5=written@1]"
        ),
        [new(GridForeignKeyRule.NoAction, RowState.Unchanged, false)] = new(
            "foreign-key [1=old 5=stored@1]",
            "remote-500 [1=old 5=stored@1]",
            "2 件・子は Unchanged [1=new 5=stored@1]",
            "1 件・子は Unchanged [1=new 5=stored@1]"
        ),
        [new(GridForeignKeyRule.NoAction, RowState.Unchanged, true)] = new(
            "foreign-key [1=old 5=stored@1]",
            "remote-500 [1=old 5=stored@1]",
            "2 件・子は Unchanged [1=new 5=stored@1]",
            "1 件・子は Unchanged [1=new 5=stored@1]"
        ),
        [new(GridForeignKeyRule.NoAction, RowState.Updated, false)] = new(
            "foreign-key [1=old 5=stored@1]",
            "remote-500 [1=old 5=stored@1]",
            "3 件・子は Unchanged [1=new 5=written@1]",
            "2 件・子は Unchanged [1=new 5=written@1]"
        ),
        [new(GridForeignKeyRule.NoAction, RowState.Updated, true)] = new(
            "foreign-key [1=old 5=stored@1]",
            "remote-500 [1=old 5=stored@1]",
            "3 件・子は Unchanged [1=new 5=written@1]",
            "2 件・子は Unchanged [1=new 5=written@1]"
        ),
        [new(GridForeignKeyRule.SetNull, RowState.Added, false)] = new(
            "3 件・子は Unchanged [1=new 5=written@1]",
            "3 件・子は Unchanged [1=new 5=written@1]",
            "3 件・子は Unchanged [1=new 5=written@1]",
            "2 件・子は Unchanged [1=new 5=written@1]"
        ),
        [new(GridForeignKeyRule.SetNull, RowState.Added, true)] = new(
            "3 件・子は Unchanged [1=new 5=written@1]",
            "3 件・子は Unchanged [1=new 5=written@1]",
            "3 件・子は Unchanged [1=new 5=written@1]",
            "2 件・子は Unchanged [1=new 5=written@1]"
        ),
        [new(GridForeignKeyRule.SetNull, RowState.Unchanged, false)] = new(
            "2 件・子は Unchanged [1=new 5=stored@-]",
            "2 件・子は Unchanged [1=new 5=stored@-]",
            "2 件・子は Unchanged [1=new 5=stored@1]",
            "1 件・子は Unchanged [1=new 5=stored@1]"
        ),
        [new(GridForeignKeyRule.SetNull, RowState.Unchanged, true)] = new(
            "2 件・子は Unchanged [1=new 5=stored@-]",
            "2 件・子は Unchanged [1=new 5=stored@-]",
            "2 件・子は Unchanged [1=new 5=stored@1]",
            "1 件・子は Unchanged [1=new 5=stored@1]"
        ),
        [new(GridForeignKeyRule.SetNull, RowState.Updated, false)] = new(
            "3 件・子は Unchanged [1=new 5=written@1]",
            "3 件・子は Unchanged [1=new 5=written@1]",
            "3 件・子は Unchanged [1=new 5=written@1]",
            "2 件・子は Unchanged [1=new 5=written@1]"
        ),
        [new(GridForeignKeyRule.SetNull, RowState.Updated, true)] = new(
            "3 件・子は Unchanged [1=new 5=written@1]",
            "3 件・子は Unchanged [1=new 5=written@1]",
            "3 件・子は Unchanged [1=new 5=written@1]",
            "2 件・子は Unchanged [1=new 5=written@1]"
        ),
    };

    /// <summary>組の全部の答え</summary>
    /// <remarks>
    /// 子が親への参照も持つと、CASCADE で EF Core 版の答えだけが変わる：前からある子が、足した親の子として残る。
    /// </remarks>
    public static IReadOnlyDictionary<ReplacedKeyCase, ReplacedKeyAnswer> All { get; } =
        WithoutReference
            .Concat(
                WithoutReference.Select(row =>
                    KeyValuePair.Create(
                        row.Key with
                        {
                            RefersToParent = true,
                        },
                        row.Key switch
                        {
                            { Rule: GridForeignKeyRule.Cascade, Child: RowState.Unchanged } =>
                                row.Value with
                                {
                                    EfCore = "1 件・子は Unchanged [1=new 5=stored@1]",
                                },
                            { Rule: GridForeignKeyRule.Cascade, Child: RowState.Updated } =>
                                row.Value with
                                {
                                    EfCore = "2 件・子は Unchanged [1=new 5=written@1]",
                                },
                            _ => row.Value,
                        }
                    )
                )
            )
            .ToDictionary();
}

/// <summary>置き換える親と子の文脈（モデルは文脈の型ごとに控えられるので、設定ごとに型を分ける）</summary>
internal sealed class ReplacedKeyContext<TRule>(DbContextOptions<ReplacedKeyContext<TRule>> options)
    : DbContext(options)
    where TRule : IGridDeleteRule
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var cart = HandwrittenRepositories.Plain(modelBuilder.Entity<CartEntity>());
        cart.HasKey(row => row.CartId);
        cart.Property(row => row.CartId).ValueGeneratedNever();
        cart.HasMany(row => row.Items)
            .WithOne(row => row.Cart)
            .HasForeignKey(row => row.CartId)
            .OnDelete(TRule.Behavior);
        var item = HandwrittenRepositories.Plain(modelBuilder.Entity<ItemEntity>());
        item.HasKey(row => row.ItemId);
        item.Property(row => row.ItemId).ValueGeneratedNever();
    }
}
