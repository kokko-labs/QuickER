using Microsoft.EntityFrameworkCore;

namespace QuickER.Tests.GeneratedBinaryFixture;

/// <summary><c>scans</c>・<c>labels</c> の版をトリガーで進めるテストのための、生成 DbContext の設定</summary>
/// <remarks>
/// SQLite の <c>RETURNING</c> は、AFTER トリガーが書く前の値を返す。使わない設定にすると、EF Core はトリガーの後の版を SELECT で読む。
/// </remarks>
public partial class QuickErDbContext
{
    partial void OnModelCreatingPartial(ModelBuilder modelBuilder)
    {
        if (Database.IsSqlite())
        {
            modelBuilder.Entity<ScanEntity>().ToTable(table => table.UseSqlReturningClause(false));
            modelBuilder.Entity<LabelEntity>().ToTable(table => table.UseSqlReturningClause(false));
        }
    }
}
