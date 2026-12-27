using System.Globalization;
using QuickER.CodeGen.CSharp.Resources;
using QuickER.Model;

namespace QuickER.CodeGen.CSharp;

/// <summary>図の、リレーションが出どころの C# の名前のぶつかりの控え（<see cref="RelationshipNameNotes"/> が前後を比べる）</summary>
public sealed class RelationshipNameSnapshot
{
    internal RelationshipNameSnapshot(IReadOnlyList<GeneratedNameConflict> conflicts) =>
        Conflicts = conflicts;

    /// <summary>ぶつかりの無い控え</summary>
    public static RelationshipNameSnapshot Empty { get; } = new([]);

    /// <summary>ぶつかり</summary>
    internal IReadOnlyList<GeneratedNameConflict> Conflicts { get; }
}

/// <summary>
/// 名前を入力しない操作（リレーションを引く・消す・種類や列ペアを変える、列や表を消す）で新しく生じた、リレーションから作る C# の名前の
/// ぶつかりの知らせ
/// </summary>
/// <remarks>
/// <para>
/// ナビゲーションの名前は、リレーションの本数と相手の表で決まる。操作は断らずに通し、C# の生成がその図を断るようになったことを
/// その場で知らせる（<see cref="NameInputRules"/> は入力した名前だけを見るので、この形を断らない）。
/// </para>
/// <para>操作の前からあったぶつかりは知らせない。画面とツールが同じ判定と同じ文を通す。</para>
/// </remarks>
public static class RelationshipNameNotes
{
    /// <summary>図の、リレーションが出どころのぶつかりを控える</summary>
    /// <param name="diagram">図</param>
    public static RelationshipNameSnapshot Capture(ErDiagram diagram)
    {
        ArgumentNullException.ThrowIfNull(diagram);

        // リレーションの無い図は、名前の検査を全部流さない
        return diagram.Relationships.Count == 0
            ? RelationshipNameSnapshot.Empty
            : new RelationshipNameSnapshot([
                .. GeneratedNameConflicts
                    .Find(diagram)
                    .Where(conflict =>
                        conflict.Origins.Any(origin =>
                            origin.Kind == GeneratedNameOriginKind.Relationship
                        )
                    ),
            ]);
    }

    /// <summary>控えの後に新しく生じたぶつかりの文（無ければ空）</summary>
    /// <param name="before">操作の前の控え</param>
    /// <param name="after">操作の後の控え</param>
    /// <param name="diagram">操作の後の図（表と列の名前を引く）</param>
    /// <param name="culture">文の言語（英語なら <see cref="CultureInfo.InvariantCulture"/>）</param>
    public static IReadOnlyList<string> Describe(
        RelationshipNameSnapshot before,
        RelationshipNameSnapshot after,
        ErDiagram diagram,
        CultureInfo culture
    )
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        ArgumentNullException.ThrowIfNull(diagram);
        ArgumentNullException.ThrowIfNull(culture);

        return
        [
            .. after
                .Conflicts.Where(conflict => !before.Conflicts.Any(conflict.IsSameAs))
                // 1 つの原因は、プロパティと、そのバッキングフィールドの両方のぶつかりとして現れる（知らせるのは先のプロパティだけ）
                .DistinctBy(conflict =>
                    string.Join(' ', conflict.Origins.Select(origin => origin.Id).Order())
                )
                .Select(conflict => Describe(conflict, diagram, culture))
                .Distinct(),
        ];
    }

    /// <summary>ツールの応答に添える英語の注意文（MCP のホストと内蔵チャットが共有する。知らせることが無ければ <c>null</c>）</summary>
    /// <param name="before">呼び出しの前の控え</param>
    /// <param name="diagram">呼び出しの後の図</param>
    public static string? DescribeForTool(RelationshipNameSnapshot before, ErDiagram diagram)
    {
        var notes = Describe(before, Capture(diagram), diagram, CultureInfo.InvariantCulture);

        return notes.Count == 0 ? null : $"Note: {string.Join(" ", notes)}";
    }

    private static string Describe(
        GeneratedNameConflict conflict,
        ErDiagram diagram,
        CultureInfo culture
    )
    {
        var relationshipId = conflict
            .Origins.First(origin => origin.Kind == GeneratedNameOriginKind.Relationship)
            .Id;
        var relationship = diagram.Relationships.Find(candidate => candidate.Id == relationshipId)!;
        var table = diagram.Entities.Find(entity => entity.Id == conflict.ScopeId)!;
        var otherId =
            relationship.SourceEntityId == table.Id
                ? relationship.TargetEntityId
                : relationship.SourceEntityId;
        var other = diagram.Entities.Find(entity => entity.Id == otherId)!;
        var column = table.Columns.Find(candidate =>
            conflict.Origins.Any(origin => origin.Id == candidate.Id)
        );

        return column is null
            ? NameInputMessages.Format(
                culture,
                nameof(Strings.RelationshipName_ClashesWithGeneratedName),
                table.TableName,
                other.TableName,
                conflict.Name
            )
            : NameInputMessages.Format(
                culture,
                nameof(Strings.RelationshipName_ClashesWithColumn),
                table.TableName,
                column.Name,
                other.TableName,
                conflict.Name
            );
    }
}
