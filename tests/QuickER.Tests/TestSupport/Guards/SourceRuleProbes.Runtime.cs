namespace QuickER.Tests.TestSupport.Guards;

/// <summary>規則の自己検査の表：生成コードのランタイム</summary>
internal static partial class SourceRuleProbes
{
    private static IEnumerable<SourceRuleProbe> Runtime() =>
        [
            // 行の型（基底・派生・制約つきの型引数）を、比較器なしで探す呼び出し・比較器なしの集合・Equals・リフレクションの Remove を拾う。
            // 比較器を渡した形・集合の Contains・行でない要素・参照の比較・ICollection でない型の Remove は拾わない
            new SourceRuleProbe(
                "runtime-row-equality-lookups-forms",
                "runtime-row-equality-lookups",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        using System;
                        using System.Collections;
                        using System.Collections.Generic;
                        using System.Linq;

                        public abstract class EntityBaseCore { }

                        public abstract class EditModelBaseCore
                        {
                            public IList? Owner { get; set; }

                            public int Position => Owner?.IndexOf(this) ?? -1;
                        }

                        public sealed class Row : EntityBaseCore { }

                        internal static class Hits
                        {
                            public static void Lists(List<Row> rows, Row row, ICollection<EntityBaseCore> others)
                            {
                                _ = rows.Contains(row);
                                _ = others.Remove(row);
                                _ = rows.Distinct().ToList();
                                _ = rows.ToHashSet();
                            }

                            public static int Generic<T>(IList<T> rows, T row)
                                where T : EntityBaseCore => rows.IndexOf(row);

                            public static void Sets(List<Row> rows)
                            {
                                _ = new HashSet<EntityBaseCore>(rows);
                                Dictionary<Row, int> places = new();
                                HashSet<Row> seen = [];
                                places.Clear();
                                seen.Clear();
                            }

                            public static bool Same(Row left, Row right) => left.Equals(right) || Equals(left, right);

                            public static object? Reflected(Type type) =>
                                type.GetMethod(nameof(ICollection<object>.Remove));
                        }

                        internal static class Misses
                        {
                            public static void Lists(List<Row> rows, Row row, List<string> names)
                            {
                                _ = rows.Contains(row, ReferenceEqualityComparer.Instance);
                                _ = rows.Distinct(ReferenceEqualityComparer.Instance).ToList();
                                _ = names.Contains("a") || names.Remove("a");
                                _ = rows.FindIndex(item => ReferenceEquals(item, row));
                            }

                            public static bool Sets(Row row)
                            {
                                var seen = new HashSet<EntityBaseCore>(ReferenceEqualityComparer.Instance);
                                return seen.Contains(row) || seen.Remove(row);
                            }

                            public static object? Reflected(Type type) => type.GetMethod(nameof(IDictionary<int, int>.Remove));
                        }
                        """,
                        "Position: IndexOf",
                        "Lists: Contains",
                        "Lists: Remove",
                        "Lists: Distinct",
                        "Lists: ToHashSet",
                        "Generic: IndexOf",
                        "Sets: new HashSet",
                        "Sets: new Dictionary",
                        "Sets: new HashSet",
                        "Same: Equals",
                        "Same: Equals",
                        "Reflected: GetMethod(Remove)"
                    ),
                ]
            ),
        ];
}
