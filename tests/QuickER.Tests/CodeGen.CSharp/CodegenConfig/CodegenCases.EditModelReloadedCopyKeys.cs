using System.Reflection;
using QuickER.CodeGen.CSharp;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Tests.CodeGen.CSharp.CodegenConfig.Judges;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig;

/// <summary>
/// 決まった行：保存済みの行を新しい親へ移してからその親を保存せずに捨てたとき、元の一覧に同じ行を読み直した EditModel（写し）が居るかを、
/// 複合キー・バイナリ・固定長の文字列のキーで見分ける形（値オブジェクトの有無の両方）
/// </summary>
/// <remarks>
/// <para>
/// 写しが居なければ、移した行は元の一覧が消す。居れば消さない。キーの一部だけが同じ行・前の文字だけが同じ行・前に空白を持つ行は別の行で、
/// 元の一覧に居ても消すのを止めない。固定長の文字列は、画面で足した行のキーが詰めの空白を持たず、読み直した行のキーが持つので、後ろの空白を
/// 除いて比べる。一覧から外した行へ、店から読み直した行を読み込めるかも、同じ比べ方で決まる（同じ行だけを受け、別の行は断る）。
/// </para>
/// <para>
/// 固定フィクスチャは、これらのキーの子の表を EditModel と一緒に持たない。生成する Repository は複合キーを受けないので、組み立てた行は
/// 手書きの小さな店へ当てる。整数のキーの形は <c>table:EditModelScenarios</c> の
/// <c>discarded-move-*</c> の行が見る。
/// </para>
/// </remarks>
internal static partial class CodegenCases
{
    private static IEnumerable<ScenarioRow<CodegenCase>> EditModelReloadedCopyKeyRows() =>
        new[] { false, true }.Select(valueObjects => new ScenarioRow<CodegenCase>(
            $"exec-edit-model-reloaded-copy-keys{(valueObjects ? "-vo" : "")}",
            null,
            "新しい親へ移してから捨てた保存済みの行は、元の一覧に同じキーの読み直した行が居るときだけ店に残る。複合キーは全部の列、バイナリは中身、"
                + $"固定長の文字列は後ろの空白を除いて比べる。外した行へ読み直した行を読み込むときも同じ（値オブジェクト {valueObjects}）",
            new CodegenCase(
                EditModelCopyKey_Diagram,
                new CodeGenerationOptions
                {
                    RootNamespace = "Test.Ns",
                    GenerateValueObjects = valueObjects,
                    GenerateRepositories = false,
                    GenerateEfCoreRepositories = false,
                },
                DialectNames.SqlServer,
                DiagnosticExpectation.Contains(),
                Compile: true,
                ExtraSources: [EditModelCopyKey_UsageSource()],
                Exec:
                [
                    EditModelCopyKey_Check("edit-model-copy-composite-key", "Parts"),
                    EditModelCopyKey_Check("edit-model-copy-binary-key", "Tags"),
                    EditModelCopyKey_Check("edit-model-copy-padded-key", "Codes"),
                ]
            )
        )
        {
            Tag = RowTag.Ledger("editmodel-move-between-parents"),
        });

    /// <summary>親の表 racks と、キーの形の違う子の表 3 つ（複合キー・バイナリ・固定長の文字列）</summary>
    private static ErDiagram EditModelCopyKey_Diagram()
    {
        var racks = new Entity { TableName = "racks" };
        var rackId = MapperDisplay_Column(racks, "rack_id", "int", key: true);
        var diagram = new ErDiagram { TargetDbms = DialectNames.SqlServer, Entities = { racks } };

        AddChild("rack_parts", ("part_no", "int"), ("lang", "nvarchar(5)"));
        AddChild("rack_tags", ("tag", "binary(4)"));
        AddChild("rack_codes", ("code", "char(10)"));
        return diagram;

        void AddChild(string table, params (string Name, string Type)[] keys)
        {
            var child = new Entity { TableName = table };

            foreach (var (name, type) in keys)
            {
                MapperDisplay_Column(child, name, type, key: true);
            }

            var parent = MapperDisplay_Column(child, "rack_id", "int");
            MapperDisplay_Column(child, "memo", "nvarchar(20)");
            diagram.Entities.Add(child);
            diagram.Relationships.Add(MapperDisplay_Relationship(racks, rackId, child, parent));
        }
    }

    /// <summary>利用者のコードの手順を呼び、返った問題をそのまま問題にする</summary>
    private static ExecCheck EditModelCopyKey_Check(string name, string method) =>
        new(
            name,
            assembly =>
                (IEnumerable<string>)
                    ProbeKit.CallStatic(
                        ProbeKit.Type(assembly, "EditModelCopyKeyUsage", "Sample.Usage"),
                        method
                    )!
        );

    /// <summary>利用者のコード（手順）</summary>
    private static GeneratedFile EditModelCopyKey_UsageSource() =>
        new()
        {
            FileName = "EditModelCopyKeyUsage.cs",
            Content = """
                #nullable enable
                using System;
                using System.Collections.Generic;
                using System.Linq;
                using Test.Ns;

                namespace Test.Ns
                {
                    public sealed partial class RackCodeEditModel
                    {
                        /// <inheritdoc />
                        protected override void CustomizeInputNormalization(string propertyName, string rawValue, ref string normalizedValue) =>
                            normalizedValue = rawValue;
                    }
                }

                namespace Sample.Usage
                {
                    internal static class EditModelCopyKeyUsage
                    {
                        /// <summary>One child table: its rows below a rack, and how a row is made, stored, read again, moved, edited and shown</summary>
                        private sealed record Table<T>(
                            string Moved,
                            string[] Others,
                            string[] Copies,
                            Func<RackEditModel, EditModelCollection<T>> RowsOf,
                            Func<RackEntity, IEnumerable<EntityBaseCore>> StoredRowsOf,
                            Func<string, T> New,
                            Func<T, EntityBaseCore> ToEntity,
                            Func<EntityBaseCore, T> Read,
                            Action<EntityBaseCore, T> LoadInto,
                            Action<T, string> SetRack,
                            Action<T, string> SetMemo,
                            Func<T, (string Key, string Rack, string Memo)> Show
                        )
                            where T : EditModelBaseCore;

                        public static List<string> Parts() =>
                            Check(new Table<RackPartEditModel>(
                                "1/ja",
                                new[] { "1/en", "2/ja" },
                                new[] { "1/ja" },
                                rack => rack.RackParts,
                                rack => rack.RackParts,
                                key =>
                                {
                                    var row = new RackPartMapper().CreateEditModel();
                                    row.BindingPartNo = key.Split('/')[0];
                                    row.BindingLang = key.Split('/')[1];
                                    return row;
                                },
                                row => new RackPartMapper().CreateEntity(row, includeRemoved: false),
                                entity => new RackPartMapper().CreateEditModel((RackPartEntity)entity),
                                (entity, row) => new RackPartMapper().ApplyToEditModel((RackPartEntity)entity, row),
                                (row, rack) => row.BindingRackId = rack,
                                (row, memo) => row.BindingMemo = memo,
                                row => ($"{row.BindingPartNo}/{row.BindingLang}", row.BindingRackId, row.BindingMemo)
                            ));

                        public static List<string> Tags() =>
                            Check(new Table<RackTagEditModel>(
                                "AQIDBA==",
                                new[] { "AQIDBQ==" },
                                new[] { "AQIDBA==" },
                                rack => rack.RackTags,
                                rack => rack.RackTags,
                                key =>
                                {
                                    var row = new RackTagMapper().CreateEditModel();
                                    row.BindingTag = key;
                                    return row;
                                },
                                row => new RackTagMapper().CreateEntity(row, includeRemoved: false),
                                entity => new RackTagMapper().CreateEditModel((RackTagEntity)entity),
                                (entity, row) => new RackTagMapper().ApplyToEditModel((RackTagEntity)entity, row),
                                (row, rack) => row.BindingRackId = rack,
                                (row, memo) => row.BindingMemo = memo,
                                row => (row.BindingTag, row.BindingRackId, row.BindingMemo)
                            ));

                        public static List<string> Codes() =>
                            Check(new Table<RackCodeEditModel>(
                                "K1",
                                new[] { " K1", "K10" },
                                new[] { "K1", "K1        " },
                                rack => rack.RackCodes,
                                rack => rack.RackCodes,
                                key =>
                                {
                                    var row = new RackCodeMapper().CreateEditModel();
                                    row.BindingCode = key;
                                    return row;
                                },
                                row => new RackCodeMapper().CreateEntity(row, includeRemoved: false),
                                entity => new RackCodeMapper().CreateEditModel((RackCodeEntity)entity),
                                (entity, row) => new RackCodeMapper().ApplyToEditModel((RackCodeEntity)entity, row),
                                (row, rack) => row.BindingRackId = rack,
                                (row, memo) => row.BindingMemo = memo,
                                // The database compares the key without the padding
                                row => (row.BindingCode.TrimEnd(' '), row.BindingRackId, row.BindingMemo)
                            ));

                        /// <summary>Runs every copy, put in before and after the new parent is discarded, and returns the ones that ended in another store</summary>
                        private static List<string> Check<T>(Table<T> table)
                            where T : EditModelBaseCore
                        {
                            var problems = new List<string>();
                            var others = table.Others.Select(key => $"1>{key}=seed").ToList();

                            foreach (var copy in new string?[] { null }.Concat(table.Copies))
                            {
                                foreach (var edited in copy is null ? new[] { false } : new[] { false, true })
                                {
                                    foreach (var copyFirst in new[] { true, false })
                                    {
                                        var what = copy is null
                                            ? $"「{table.Moved}」を移して捨てた・写しなし"
                                            : $"「{table.Moved}」を移して捨てた・写し「{copy}」{(edited ? "を編集" : "")}・{(copyFirst ? "捨てる前" : "捨てた後")}に入れた";
                                        var expected = string.Join(" | ", (copy is null
                                                ? others
                                                : others.Append($"1>{table.Moved}={(edited ? "edited" : "seed")}"))
                                            .Order(StringComparer.Ordinal));
                                        var actual = Run(table, copy, edited, copyFirst);

                                        if (actual != expected)
                                        {
                                            problems.Add($"{what}: 店 {actual}（期待 {expected}）");
                                        }
                                    }
                                }
                            }

                            foreach (var (key, same) in table.Copies.Select(key => (key, true)).Concat(table.Others.Select(key => (key, false))))
                            {
                                var expected = same ? string.Join(" | ", others.Order(StringComparer.Ordinal)) : "断る";
                                var actual = Run(table, key, edited: false, copyFirst: false, loadsIntoRemoved: true);

                                if (actual != expected)
                                {
                                    problems.Add($"「{table.Moved}」を外して「{key}」を読み込んだ: {actual}（期待 {expected}）");
                                }
                            }

                            return problems;
                        }

                        /// <summary>Moves a stored row to a new parent and discards that parent, or only removes the row and loads a row read again into it; then saves twice and shows the store</summary>
                        private static string Run<T>(Table<T> table, string? copy, bool edited, bool copyFirst, bool loadsIntoRemoved = false)
                            where T : EditModelBaseCore
                        {
                            var mapper = new RackMapper();
                            var seed = NewRack("1");
                            var store = new SortedDictionary<string, (string Rack, string Memo)>(StringComparer.Ordinal);

                            foreach (var key in table.Others.Prepend(table.Moved))
                            {
                                table.RowsOf(seed).Add(Row(key));
                                store.Add(key, ("1", "seed"));
                            }

                            var stored = mapper.CreateEntity(seed, includeRemoved: true);
                            stored.RowState = RowState.Unchanged;

                            foreach (var row in table.StoredRowsOf(stored))
                            {
                                row.RowState = RowState.Unchanged;
                            }

                            var racks = mapper.CreateEditModels(new[] { stored });
                            var home = table.RowsOf(racks[0]);
                            var moved = home.Single(row => table.Show(row).Key == table.Moved);
                            home.Remove(moved);

                            if (loadsIntoRemoved)
                            {
                                var entity = table.ToEntity(Row(copy!));
                                entity.RowState = RowState.Unchanged;

                                try
                                {
                                    table.LoadInto(entity, moved);
                                }
                                catch (InvalidOperationException)
                                {
                                    return "断る";
                                }
                            }
                            else
                            {
                                MoveAndDiscard();
                            }

                            // The second save writes nothing more
                            for (var i = 0; i < 2; i++)
                            {
                                var entities = mapper.CreateEntities(racks, includeRemoved: true);

                                foreach (var rows in entities.Select(table.StoredRowsOf))
                                {
                                    foreach (var entity in rows.ToList())
                                    {
                                        if (Write(entity, first: i == 0) is { } refusal)
                                        {
                                            return refusal;
                                        }

                                        // As a graph save does: it records that the row is gone, and takes it out of the entity it was below
                                        if (entity.IsRemoved)
                                        {
                                            entity.IsKeptBySave = false;
                                            ((System.Collections.IList)rows).Remove(entity);
                                        }
                                    }
                                }

                                mapper.AcceptSaved(racks, entities);
                            }

                            return string.Join(" | ", store.Select(row => $"{row.Value.Rack}>{row.Key}={row.Value.Memo}").Order(StringComparer.Ordinal))
                                + (racks.HasChanges ? "・変更が残る" : "");

                            void MoveAndDiscard()
                            {
                                var fresh = NewRack("9");
                                racks.Add(fresh);
                                table.SetRack(moved, "9");
                                table.RowsOf(fresh).Add(moved);

                                if (copyFirst)
                                {
                                    PutCopy();
                                }

                                racks.Remove(fresh);

                                if (!copyFirst)
                                {
                                    PutCopy();
                                }
                            }

                            // Writes a row the way a repository of the application does, and returns what the database refuses
                            string? Write(EntityBaseCore entity, bool first)
                            {
                                var (key, rack, memo) = table.Show(table.Read(entity));
                                var state = entity.RowState;

                                if (state == RowState.Unchanged)
                                {
                                    return null;
                                }

                                if (!first)
                                {
                                    return $"2 回目の保存が「{key}」を {state} で書く";
                                }

                                if (store.ContainsKey(key) == (state == RowState.Added))
                                {
                                    return $"「{key}」の {state} を DB が断る";
                                }

                                store.Remove(key);

                                if (state != RowState.Removed)
                                {
                                    store.Add(key, (rack, memo));
                                    entity.RowState = RowState.Unchanged;
                                }

                                return null;
                            }

                            T Row(string key)
                            {
                                var row = table.New(key);
                                table.SetRack(row, "1");
                                table.SetMemo(row, "seed");
                                return row;
                            }

                            void PutCopy()
                            {
                                if (copy is null)
                                {
                                    return;
                                }

                                var entity = table.ToEntity(Row(copy));
                                entity.RowState = RowState.Unchanged;
                                var row = table.Read(entity);

                                if (edited)
                                {
                                    table.SetMemo(row, "edited");
                                }

                                home.Add(row);
                            }
                        }

                        private static RackEditModel NewRack(string id)
                        {
                            var rack = new RackMapper().CreateEditModel();
                            rack.BindingRackId = id;
                            return rack.IsAdded ? rack : throw new InvalidOperationException("新しい行でない");
                        }
                    }
                }
                """,
        };
}
