using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using QuickER.Runtime;
using QuickER.Runtime.InMemory;
using Xunit;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>Before が保存済みの行の主キーを変えた保存を断る判定と、手元の主キーを始めの値へ戻す処理を、主キーの形ごとに検証するテストクラス</summary>
/// <remarks>
/// 実装先ごとの答えと DB の行は、時点 × 手 × 操作 × 場所の総当たり（<see cref="SaveHookGridTests"/>）が整数のキーで確かめる。
/// ここには、総当たりが作らない主キーの形（複合キーの 1 列・値オブジェクト・配列・時差）と、同じ値の書き直しを置く。
/// 判定は全部の実装先が同じ部品を通すので、インメモリの 1 本で見る。
/// </remarks>
public sealed class SaveHookRekeyTests
{
    private static readonly DateTimeOffset Noon = new(2026, 1, 2, 12, 0, 0, TimeSpan.Zero);

    /// <summary>4 列の複合キーを持つ行</summary>
    [Table("stamped")]
    private sealed class StampedEntity : EntityBaseCore
    {
        [Key]
        [Column("region")]
        public string Region { get; set; } = "jp";

        [Key]
        [Column("code")]
        public CodeValue Code { get; set; } = CodeValue.Create("a1");

        [Key]
        [Column("digest")]
        public byte[] Digest { get; set; } = [1, 2];

        [Key]
        [Column("moment")]
        public DateTimeOffset Moment { get; set; } = Noon;
    }

    /// <summary>Before が主キーにすること</summary>
    public enum Edit
    {
        /// <summary>文字列の列だけを変える</summary>
        Text,

        /// <summary>値オブジェクトの列だけを変える</summary>
        ValueObject,

        /// <summary>配列の列を、同じ配列の中で変える</summary>
        ArrayInPlace,

        /// <summary>日時の列の時差だけを変える（同じ時刻）</summary>
        Offset,

        /// <summary>全部の列へ、同じ値の別のインスタンスを入れる</summary>
        SameValues,
    }

    /// <summary>行：手・始めの状態・Before の答え</summary>
    public static MatrixTheoryData<Edit, RowState, bool> Rows() =>
        new(Enum.GetValues<Edit>(), Enum.GetValues<RowState>(), [true, false]);

    [Theory(
        DisplayName = "[Save フック] 保存済みの行の主キーを Before が変えると、キーの 1 列だけでも、行を飛ばしても断る"
    )]
    [MemberData(nameof(Rows))]
    public async Task Ask_RefusesAnotherKeyOfStoredRows(Edit edit, RowState state, bool skips)
    {
        var row = new StampedEntity { RowState = state };
        // 変更なしの行の Before は呼ばれないので、ほかの行の Before が変える
        var asker =
            state == RowState.Unchanged
                ? new StampedEntity { Region = "us", RowState = RowState.Updated }
                : row;
        StampedEntity[] roots = asker == row ? [row] : [row, asker];
        var consistency = GraphConsistency.Check(roots, cascadeSave: true, cascadeDelete: true);

        var ask = () =>
            GraphSaveOperations.AskAsync(
                roots,
                cascadeSave: true,
                cascadeDelete: true,
                consistency,
                new SaveHookSession(
                    new SaveHookRegistry().Add(
                        new RekeyingHook<StampedEntity>(asker, () => Apply(edit, row), skips)
                    ),
                    requireAllOperations: false
                ),
                TestContext.Current.CancellationToken
            );

        if (state == RowState.Added || edit == Edit.SameValues)
        {
            await ask.Should().NotThrowAsync();
            return;
        }

        var refusal = await ask.Should().ThrowAsync<InvalidOperationException>();
        refusal
            .Which.Message.Should()
            .StartWith(
                "The graph cannot be saved: a save hook changed the primary key of the stored StampedEntity from "
            )
            .And.Contain(edit is Edit.Text ? "eu" : "jp");

        // 変えたキーが手元に残ると、送り直した保存はそのキーを始めのキーと読み、断らずに別の行へ書く
        consistency.RestoreKeys();
        var original = new StampedEntity();
        row.Region.Should().Be(original.Region);
        row.Code.Should().Be(original.Code);
        row.Digest.Should().Equal(original.Digest);
        row.Moment.EqualsExact(original.Moment).Should().BeTrue();
    }

    /// <remarks>
    /// 始めからグラフにある行の「始め」は、どの Before も呼ばれる前。フックが足した行の「始め」は、足した先の行の Before が
    /// 終わった時で、足したフックが入れたキーがその行のキーになる。
    /// </remarks>
    [Theory(
        DisplayName = "[Save フック] フックが足した保存済みの行も、後の Before が主キーを変えると断る（足したフックの入れたキーは断らない）"
    )]
    [MemberData(nameof(AddedRows))]
    public async Task Ask_RefusesAnotherKeyOfStoredRowsAHookAdded(RowState state, bool later)
    {
        var parent = new GridEntity { RowId = 1, RowState = RowState.Updated };
        var last = new GridEntity { RowId = 2, RowState = RowState.Updated };
        var added = new GridEntity
        {
            RowId = 3,
            AboveId = 1,
            RowState = state,
        };
        GridEntity[] roots = [parent, last];
        var hooks = new SaveHookRegistry()
            .Add(
                new RekeyingHook<GridEntity>(
                    parent,
                    () =>
                    {
                        parent.Below.Add(added);

                        if (!later)
                        {
                            added.RowId = 70;
                        }
                    },
                    skips: false
                )
            )
            .Add(
                new RekeyingHook<GridEntity>(
                    last,
                    () => added.RowId = later ? 70 : added.RowId,
                    skips: false
                )
            );

        var ask = () =>
            GraphSaveOperations.AskAsync(
                roots,
                cascadeSave: true,
                cascadeDelete: true,
                GraphConsistency.Check(roots, cascadeSave: true, cascadeDelete: true),
                new SaveHookSession(hooks, requireAllOperations: false),
                TestContext.Current.CancellationToken
            );

        if (state == RowState.Added || !later)
        {
            await ask.Should().NotThrowAsync();
            return;
        }

        (await ask.Should().ThrowAsync<InvalidOperationException>())
            .Which.Message.Should()
            .Contain("the primary key of the stored GridEntity from 3 to 70");
    }

    /// <summary>行：足す行の状態・主キーを変えるのが、足したフックでなく後の Before か</summary>
    public static MatrixTheoryData<RowState, bool> AddedRows() =>
        new(Enum.GetValues<RowState>(), [true, false]);

    private static void Apply(Edit edit, StampedEntity row)
    {
        switch (edit)
        {
            case Edit.Text:
                row.Region = "eu";
                break;
            case Edit.ValueObject:
                row.Code = CodeValue.Create("b2");
                break;
            case Edit.ArrayInPlace:
                row.Digest[0] = 9;
                break;
            case Edit.Offset:
                row.Moment = Noon.ToOffset(TimeSpan.FromHours(9));
                break;
            case Edit.SameValues:
                row.Region = new string(row.Region.ToCharArray());
                row.Code = CodeValue.Create("a1");
                row.Digest = [.. row.Digest];
                row.Moment = new DateTimeOffset(row.Moment.Ticks, row.Moment.Offset);
                break;
            default:
                throw new InvalidOperationException($"知らない手 {edit}");
        }
    }

    /// <summary>名指しした行の Before で主キーを変えるフック</summary>
    private sealed class RekeyingHook<TEntity>(TEntity at, Action edit, bool skips)
        : ISaveHook<TEntity>
        where TEntity : EntityBaseCore
    {
        public Task<SaveHookDecision> BeforeSaveAsync(
            TEntity entity,
            SaveOperation operation,
            CancellationToken cancellationToken = default
        )
        {
            if (ReferenceEquals(entity, at))
            {
                edit();
            }

            return Task.FromResult(
                skips ? SaveHookDecision.Skip("rekeyed") : SaveHookDecision.Proceed
            );
        }

        public Task AfterSaveAsync(
            TEntity entity,
            SaveOperation operation,
            ISaveHookContext context,
            CancellationToken cancellationToken = default
        ) => Task.CompletedTask;
    }
}
