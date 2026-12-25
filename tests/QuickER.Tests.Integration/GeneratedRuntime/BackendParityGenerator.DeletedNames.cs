using System;
using QuickER.Tests.GeneratedBackendParityFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 乱数の操作の列の、名前を変えてから削除の印を付けた顧客の、保存先にまだある一意な名前を取る手
/// </summary>
/// <remarks>
/// 手は 1 対 1 の子の列（<see cref="AppendProfileTail"/>）の後に、本流と別の乱数の列（<see cref="DeletedNameSeed"/>）だけで引く。
/// 手が挿入する顧客はこの手だけが使い、保存先の行のモデルに載せないので、ほかの手が選ぶ行も変えない。
/// </remarks>
public sealed partial class BackendParityGenerator
{
    /// <summary>手を置く種の割合（2 回に 1 回）</summary>
    private const int DeletedNameTailRate = 2;

    /// <summary>名前を変えてから消す顧客のキー（ほかの手と決まった形のシナリオのキーと重ならない）</summary>
    private const int EditedThenDeletedCustomer = 950;

    /// <summary>消す顧客の元の名前を取る顧客のキー</summary>
    private const int DeletedNameTaker = 951;

    private readonly Random _deletedNames;

    /// <summary>名前を変えてから消す手を引く乱数の列の種（本流の列とほかの列と別にする）</summary>
    public static int DeletedNameSeed(int seed) => unchecked(seed * 6067 + 8231);

    /// <summary>
    /// 種の半分で、顧客の名前を変えてから削除の印を付け、同じ保存の別の顧客がその元の名前を取るグラフ保存を 1 回置く
    /// （消す顧客は取る顧客の紹介先か、もう 1 つの根。もう 1 つの根なら、取る顧客は新しい行か更新する行で、根を渡す順はどちらも）
    /// </summary>
    private void AppendDeletedNameTail()
    {
        if (_deletedNames.Next(DeletedNameTailRate) != 0)
        {
            return;
        }

        _step++;
        var below = _deletedNames.Next(2) == 0;
        var takerIsNew = !below && _deletedNames.Next(2) == 0;
        var name = $"X{_step}";

        if (!takerIsNew)
        {
            _ops.Add(new InsertOp(new CustomerRow(DeletedNameTaker, $"Y{_step}")));
        }

        _ops.Add(
            new InsertOp(
                new CustomerRow(
                    EditedThenDeletedCustomer,
                    name,
                    Referrer: below ? DeletedNameTaker : null
                )
            )
        );

        if (takerIsNew)
        {
            _ops.Add(
                new NewRootOp(TailHolder, new CustomerRow(DeletedNameTaker, name), RowState.Added)
            );
        }
        else
        {
            _ops.Add(new LoadOp(TailHolder, "customers", DeletedNameTaker));
            _ops.Add(new EditCustomerOp(TailHolder, DeletedNameTaker, NewName: name));
        }

        var deleted = below ? TailHolder : TailTarget;
        _ops.Add(
            below
                ? new AttachChildCustomerOp(TailHolder, EditedThenDeletedCustomer)
                : new LoadOp(TailTarget, "customers", EditedThenDeletedCustomer)
        );
        _ops.Add(new EditCustomerOp(deleted, EditedThenDeletedCustomer, NewName: $"Z{_step}"));
        _ops.Add(new MarkRemovedOp(deleted, $"customers/{EditedThenDeletedCustomer}"));

        if (below)
        {
            var mode =
                _deletedNames.Next(2) == 0
                    ? ConcurrencyMode.Optimistic
                    : ConcurrencyMode.ForceOverwrite;
            _ops.Add(
                new SaveOp(TailHolder, new(Mode: mode))
                {
                    Shape = ParityGraphShape.TakesDeletedName,
                }
            );
        }
        else
        {
            _ops.Add(
                new SaveManyCustomersOp(
                    _deletedNames.Next(2) == 0 ? [TailHolder, TailTarget] : [TailTarget, TailHolder]
                )
                {
                    Shape = ParityGraphShape.TakesDeletedName,
                }
            );
        }
    }
}
