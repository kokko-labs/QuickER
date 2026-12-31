using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;
using QuickER.Runtime;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>代替キーの網の表の行</summary>
[Table("code_rows")]
[UniqueConstraint("Code", Name = "UQ_code_rows_code")]
internal sealed class CodeEntity : EntityBaseCore
{
    [Key]
    [Column("row_id")]
    public int RowId { get; set; }

    [Column("code")]
    public string Code { get; set; } = "";

    [Column("ref_code")]
    public string? RefCode { get; set; }

    [NavigationReference("code_rows", "code", "code_rows", "ref_code", false, false, true)]
    public CodeEntity? Reference { get; set; }
}

/// <summary>代替キーの網の表の文脈</summary>
internal sealed class CodeContext(DbContextOptions<CodeContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.Entity<CodeEntity>(entity =>
        {
            HandwrittenRepositories.Plain(entity);
            entity.HasKey(row => row.RowId);
            entity.Property(row => row.RowId).ValueGeneratedNever();
            entity
                .HasOne(row => row.Reference)
                .WithMany()
                .HasForeignKey(row => row.RefCode)
                .HasPrincipalKey(row => row.Code)
                .OnDelete(DeleteBehavior.ClientNoAction);
        });
}

/// <summary>明細のコレクションを先に持つ、3 段の親</summary>
[Table("deep_orders")]
internal sealed class DeepOrderLinesFirst<TShipment> : EntityBaseCore
    where TShipment : DeepShipmentRow
{
    [Key]
    [Column("row_id")]
    public int RowId { get; set; }

    [NavigationReference("deep_orders", "row_id", "deep_lines", "above_id", true, true, false)]
    public List<DeepLine<TShipment>> Lines { get; set; } = [];

    [NavigationReference("deep_orders", "row_id", "deep_shipments", "above_id", true, true, false)]
    public List<TShipment> Shipments { get; set; } = [];
}

/// <summary>出荷のコレクションを先に持つ、3 段の親</summary>
[Table("deep_orders")]
internal sealed class DeepOrderShipmentsFirst<TShipment> : EntityBaseCore
    where TShipment : DeepShipmentRow
{
    [Key]
    [Column("row_id")]
    public int RowId { get; set; }

    [NavigationReference("deep_orders", "row_id", "deep_shipments", "above_id", true, true, false)]
    public List<TShipment> Shipments { get; set; } = [];

    [NavigationReference("deep_orders", "row_id", "deep_lines", "above_id", true, true, false)]
    public List<DeepLine<TShipment>> Lines { get; set; } = [];
}

/// <summary>孫（明細の内訳）を持つ子</summary>
[Table("deep_lines")]
internal sealed class DeepLine<TShipment> : EntityBaseCore
    where TShipment : DeepShipmentRow
{
    [Key]
    [Column("row_id")]
    public int RowId { get; set; }

    [Column("above_id")]
    public int? AboveId { get; set; }

    [NavigationReference("deep_lines", "row_id", "deep_details", "above_id", true, true, false)]
    public List<DeepDetail<TShipment>> Details { get; set; } = [];
}

/// <summary>孫が指すほうの子（出荷）の列</summary>
internal abstract class DeepShipmentRow : EntityBaseCore
{
    [Key]
    [Column("row_id")]
    public int RowId { get; set; }

    [Column("above_id")]
    public int? AboveId { get; set; }
}

/// <summary>内訳へのリレーションを、グラフ保存が辿る出荷</summary>
[Table("deep_shipments")]
internal sealed class DeepShipment : DeepShipmentRow
{
    [NavigationReference("deep_shipments", "row_id", "deep_details", "link_id", true, true, false)]
    public List<DeepDetail<DeepShipment>> Details { get; set; } = [];
}

/// <summary>内訳へのリレーションを、グラフ保存の対象から外した出荷</summary>
[Table("deep_shipments")]
internal sealed class DeepShipmentWithExcludedLink : DeepShipmentRow
{
    [NavigationReference("deep_shipments", "row_id", "deep_details", "link_id", true, false, false)]
    public List<DeepDetail<DeepShipmentWithExcludedLink>> Details { get; set; } = [];
}

/// <summary>明細の下にあり、出荷を指す孫</summary>
[Table("deep_details")]
internal sealed class DeepDetail<TShipment> : EntityBaseCore
    where TShipment : DeepShipmentRow
{
    [Key]
    [Column("row_id")]
    public int RowId { get; set; }

    [Column("above_id")]
    public int? AboveId { get; set; }

    [Column("link_id")]
    public int? LinkId { get; set; }

    [NavigationReference("deep_lines", "row_id", "deep_details", "above_id", false, false, true)]
    public DeepLine<TShipment>? Line { get; set; }

    [NavigationReference("deep_shipments", "row_id", "deep_details", "link_id", false, false, true)]
    public TShipment? Shipment { get; set; }
}

/// <summary>3 段の表の文脈（モデルは文脈の型ごとに控えられるので、親と設定ごとに型を分ける）</summary>
internal sealed class DeepContext<TOrder, TShipment, TRule>(
    DbContextOptions<DeepContext<TOrder, TShipment, TRule>> options
) : DbContext(options)
    where TOrder : EntityBaseCore
    where TShipment : DeepShipmentRow
    where TRule : IGridDeleteRule
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var order = HandwrittenRepositories.Plain(modelBuilder.Entity<TOrder>());
        order.Property("RowId").ValueGeneratedNever();
        order
            .HasMany<DeepLine<TShipment>>("Lines")
            .WithOne()
            .HasForeignKey(row => row.AboveId)
            .OnDelete(TRule.Behavior);
        order
            .HasMany<TShipment>("Shipments")
            .WithOne()
            .HasForeignKey(row => row.AboveId)
            .OnDelete(TRule.Behavior);
        var line = HandwrittenRepositories.Plain(modelBuilder.Entity<DeepLine<TShipment>>());
        line.Property(row => row.RowId).ValueGeneratedNever();
        line.HasMany(row => row.Details)
            .WithOne(row => row.Line)
            .HasForeignKey(row => row.AboveId)
            .OnDelete(TRule.Behavior);
        var shipment = HandwrittenRepositories.Plain(modelBuilder.Entity<TShipment>());
        shipment.Property(row => row.RowId).ValueGeneratedNever();
        shipment
            .HasMany<DeepDetail<TShipment>>("Details")
            .WithOne(row => row.Shipment)
            .HasForeignKey(row => row.LinkId)
            .OnDelete(TRule.Behavior);
        HandwrittenRepositories
            .Plain(modelBuilder.Entity<DeepDetail<TShipment>>())
            .Property(row => row.RowId)
            .ValueGeneratedNever();
    }
}
