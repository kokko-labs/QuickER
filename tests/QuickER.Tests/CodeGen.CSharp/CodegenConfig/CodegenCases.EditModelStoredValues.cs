using System.Reflection;
using QuickER.CodeGen.CSharp;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Tests.CodeGen.CSharp.CodegenConfig.Judges;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig;

/// <summary>
/// 決まった行：EditModel の値が変わったかの判定（複合・バイナリ・日時・文字列の主キーの打ち直しの断りと、時差だけの編集）の、
/// 値オブジェクトの有無の両方の形
/// </summary>
/// <remarks>
/// 固定フィクスチャは複合主キーの表と、値オブジェクトなしのバイナリ・<c>DateTimeOffset</c> の主キーを持たない。手順は生成物と一緒に
/// コンパイルする利用者のコード（<see cref="EditModelStoredValue_UsageSource"/>）に書き、値は画面の入力のプロパティ（<c>Binding…</c>）だけで
/// 書く。
/// </remarks>
internal static partial class CodegenCases
{
    private static IEnumerable<ScenarioRow<CodegenCase>> EditModelStoredValueRows() =>
        new[] { false, true }.Select(valueObjects => new ScenarioRow<CodegenCase>(
            $"exec-edit-model-stored-values{(valueObjects ? "-vo" : "")}",
            null,
            "EditModel の値が変わったかの判定：複合キーのどの列の打ち直しも（大文字小文字・時差だけの違いも）断り、内容が同じバイナリは"
                + "断らない。読み込んだときに画面に出ていた文字列へ打ち直せば（前後に空白を持つキーも）元のキーに戻る。"
                + "時差だけを変えた DateTimeOffset の編集は保存する行になり、受け入れの間に打っても残る。"
                + "一覧から外した行への読み込みは、全部のキーの列が同じ店の行だけを受け、比べるために別の EditModel を作らない"
                + $"（値オブジェクト {valueObjects}）",
            new CodegenCase(
                EditModelStoredValue_Diagram,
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
                ExtraSources: [EditModelStoredValue_UsageSource()],
                Exec:
                [
                    EditModelStoredValue_Check("edit-model-stored-key-edited", "KeyEdited"),
                    EditModelStoredValue_Check("edit-model-stored-key-restored", "KeyRestored"),
                    EditModelStoredValue_Check("edit-model-offset-only-edit", "OffsetOnlyEdit"),
                    EditModelStoredValue_Check("edit-model-load-while-out", "LoadedWhileOut"),
                ]
            )
        )
        {
            Tag = RowTag.Ledger("editmodel-stored-key-edited"),
        });

    /// <summary>複合主キー（バイナリ・日時・文字列）と、日時・小数の列を持つ表</summary>
    private static ErDiagram EditModelStoredValue_Diagram()
    {
        var stamps = new Entity { TableName = "stamps" };
        MapperDisplay_Column(stamps, "code", "binary(4)", key: true);
        MapperDisplay_Column(stamps, "started_at", "datetimeoffset(7)", key: true);
        MapperDisplay_Column(stamps, "region", "nvarchar(10)", key: true);
        MapperDisplay_Column(stamps, "opened_at", "datetime2(7)", key: true);
        MapperDisplay_Column(stamps, "slot", "time(7)", key: true);
        MapperDisplay_Column(stamps, "held_on", "date", key: true);
        MapperDisplay_Column(stamps, "rate", "decimal(10,4)", key: true);
        // 基底の bool のプロパティを、型の違うキーの列が隠す名前
        MapperDisplay_Column(stamps, "has_changes", "int", key: true);
        MapperDisplay_Column(stamps, "noted_at", "datetimeoffset(7)", nullable: true);
        MapperDisplay_Column(stamps, "price", "decimal(10,2)", nullable: true);
        MapperDisplay_Column(stamps, "memo", "nvarchar(20)", nullable: true);

        return new ErDiagram { TargetDbms = DialectNames.SqlServer, Entities = { stamps } };
    }

    /// <summary>利用者のコードの手順を呼び、返った問題をそのまま問題にする</summary>
    private static ExecCheck EditModelStoredValue_Check(string name, string method) =>
        new(
            name,
            assembly =>
                (IEnumerable<string>)
                    ProbeKit.CallStatic(
                        ProbeKit.Type(assembly, "EditModelStoredValueUsage", "Sample.Usage"),
                        method
                    )!
        );

    /// <summary>利用者のコード（手順）</summary>
    private static GeneratedFile EditModelStoredValue_UsageSource() =>
        new()
        {
            FileName = "EditModelStoredValueUsage.cs",
            Content = """
                #nullable enable
                using System;
                using System.Collections.Generic;
                using System.Globalization;
                using Test.Ns;

                namespace Test.Ns
                {
                    public sealed partial class StampEditModel
                    {
                        /// <summary>Keeps the leading and trailing whitespace of the input (off: the default trimming).</summary>
                        internal bool KeepsSpaces { get; set; }

                        /// <summary>The number of edit models created so far.</summary>
                        internal static int Created { get; private set; }

                        /// <summary>Counts the edit model.</summary>
                        public StampEditModel() => Created++;

                        /// <inheritdoc />
                        protected override void CustomizeInputNormalization(string propertyName, string rawValue, ref string normalizedValue)
                        {
                            if (KeepsSpaces)
                            {
                                normalizedValue = rawValue;
                            }
                        }
                    }
                }

                namespace Sample.Usage
                {
                    internal static class EditModelStoredValueUsage
                    {
                        private const string Nine = "2026-12-24 10:00:00 +09:00";
                        private const string Utc = "2026-12-24 01:00:00 +00:00";

                        private static StampEditModel Loaded(string region = "east")
                        {
                            var input = new StampMapper().CreateEditModel();
                            input.KeepsSpaces = true;
                            input.BindingCode = "AQIDBA==";
                            input.BindingStartedAt = Nine;
                            input.BindingRegion = region;
                            input.BindingOpenedAt = "2026-12-24 10:00:00.1234567";
                            input.BindingSlot = "10:00:00.1234567";
                            input.BindingHeldOn = "2026-12-24";
                            input.BindingRate = "1.2500";
                            input.BindingHasChanges = "7";
                            input.BindingNotedAt = Nine;
                            input.BindingPrice = "1.5";
                            input.BindingMemo = "note  ";
                            var row = new StampMapper().CreateEntity(input, includeRemoved: false);
                            row.RowState = RowState.Unchanged;
                            return new StampMapper().CreateEditModel(row);
                        }

                        private static void Same(List<string> problems, string what, object? actual, object? expected)
                        {
                            if (!Equals(actual, expected))
                            {
                                problems.Add($"{what}: {actual ?? "null"}（期待 {expected ?? "null"}）");
                            }
                        }

                        private static string Refusal(StampEditModel model)
                        {
                            try
                            {
                                new StampMapper().CreateEntity(model, includeRemoved: true);
                                return "";
                            }
                            catch (InvalidOperationException ex)
                            {
                                return ex.Message;
                            }
                        }

                        public static List<string> KeyEdited()
                        {
                            var problems = new List<string>();

                            foreach (var (what, name, edit) in new (string, string, Action<StampEditModel>)[]
                            {
                                ("バイナリ", "Code from AQIDBA== to AQIDBQ==", row => row.BindingCode = "AQIDBQ=="),
                                ("日時", "StartedAt from ", row => row.BindingStartedAt = "2026-12-25 10:00:00 +09:00"),
                                ("時差だけ", "StartedAt from 2026-12-24T10:00:00.0000000+09:00 to 2026-12-24T01:00:00.0000000+00:00", row => row.BindingStartedAt = Utc),
                                ("文字列", "Region from east to west", row => row.BindingRegion = "west"),
                                ("大文字小文字だけ", "Region from east to EAST", row => row.BindingRegion = "EAST"),
                            })
                            {
                                var model = Loaded();
                                Same(problems, $"{what}: 打ち直す前の断り", Refusal(model), "");
                                edit(model);
                                Same(problems, $"{what}: 名指し（{Refusal(model)}）", Refusal(model).Contains(name), true);
                                Same(problems, $"{what}: ほかの列を名指さない", Refusal(model).Split(" from ").Length, 2);
                                Same(problems, $"{what}: Validate", model.Validate(), false);
                            }

                            var both = Loaded();
                            both.BindingCode = "AQIDBQ==";
                            both.BindingRegion = "west";
                            Same(problems, "2 列の名指し", Refusal(both).Contains("AQIDBQ==, Region from east to west"), true);

                            // 打ち直して戻すと、バイナリは別の配列でも同じ内容になる
                            var restored = Loaded();
                            restored.BindingCode = "AQIDBQ==";
                            restored.BindingCode = "AQIDBA==";
                            Same(problems, "内容が同じバイナリの断り", Refusal(restored), "");
                            Same(problems, "内容が同じバイナリの Validate", restored.Validate(), true);

                            // 入力の変換が端の空白を落とすので、確定値は変わらない
                            var spaced = Loaded();
                            spaced.BindingRegion = "east ";
                            Same(problems, "末尾の空白だけの入力の断り", Refusal(spaced), "");

                            return problems;
                        }

                        private static object? RegionOf(StampEditModel model) =>
                            new StampMapper().CreateEntity(model, includeRemoved: true).Region;

                        public static List<string> KeyRestored()
                        {
                            var problems = new List<string>();

                            // DB が空白で詰めたキー・前に空白を持つキー・空白の無いキー（対照）
                            foreach (var stored in new[] { "east      ", " east", "east" })
                            {
                                var key = RegionOf(Loaded(stored));

                                // 画面に出ていた文字列そのものと、端の空白を打たなかった入力（変換が端の空白を落とす列では同じ入力）
                                foreach (var typed in new[] { stored, "east" })
                                {
                                    var what = $"「{stored}」へ「{typed}」";

                                    void Restored(string how, StampEditModel model)
                                    {
                                        Same(problems, $"{what}・{how}: Validate", model.Validate(), true);
                                        Same(problems, $"{what}・{how}: 断り", Refusal(model), "");
                                        Same(problems, $"{what}・{how}: キー", Refusal(model) == "" ? RegionOf(model) : null, key);
                                        Same(problems, $"{what}・{how}: 画面の文字列", model.BindingRegion, stored);
                                    }

                                    // 触らずに書き戻す（グリッドの確定）：編集にならず、画面の表示だけを戻す
                                    var untouched = Loaded(stored);
                                    var shown = 0;
                                    untouched.PropertyChanged += (_, e) => shown += e.PropertyName == "BindingRegion" ? 1 : 0;
                                    untouched.BindingRegion = typed;
                                    Same(problems, $"{what}・触らず: 状態", untouched.RowState, RowState.Unchanged);
                                    Same(problems, $"{what}・触らず: 表示の通知", shown, typed == stored ? 0 : 1);
                                    Restored("触らず", untouched);

                                    // 別の値を打って断られた後に戻す（名指しのエラーも消える）
                                    var edited = Loaded(stored);
                                    edited.BindingRegion = "west";
                                    Same(problems, $"{what}: 打ち直しの Validate", edited.Validate(), false);
                                    edited.BindingRegion = typed;
                                    Same(problems, $"{what}: 戻した直後のエラー", edited.HasErrors, false);
                                    Restored("打ち直した後", edited);

                                    // 変換できない入力（値オブジェクトの長さの違反）と空の入力の後に戻す
                                    var rejected = Loaded(stored);
                                    rejected.BindingRegion = "12345678901";
                                    rejected.BindingRegion = "";
                                    rejected.BindingRegion = typed;
                                    Restored("長すぎる入力と空の後", rejected);

                                    // 組み立ての後に打ち直して戻しても、受け入れの後に編集として残らない
                                    var between = Loaded(stored);
                                    between.BindingPrice = "2";
                                    var saved = new StampMapper().CreateEntity(between, includeRemoved: true);
                                    between.BindingRegion = "west";
                                    between.BindingRegion = typed;
                                    saved.RowState = RowState.Unchanged;
                                    new StampMapper().AcceptSaved(between, saved);
                                    Same(problems, $"{what}・受け入れの間: 状態", between.RowState, RowState.Unchanged);
                                    Restored("受け入れの間", between);

                                    // 削除の印の行も同じ
                                    var removed = Loaded(stored);
                                    removed.BindingRegion = "west";
                                    removed.MarkRemoved();
                                    removed.BindingRegion = typed;
                                    Same(problems, $"{what}・削除の印: 断り", Refusal(removed), "");
                                }

                                // 複合キーのほかの列の打ち直しは、戻した列に依らず名指す
                                var other = Loaded(stored);
                                other.BindingCode = "AQIDBQ==";
                                other.BindingRegion = "west";
                                other.BindingRegion = stored;
                                Same(problems, $"「{stored}」: ほかの列だけの名指し（{Refusal(other)}）", Refusal(other).Contains("(Code from AQIDBA== to AQIDBQ==)"), true);

                                // 空白を残す列では、空白の違う入力は別のキー
                                var kept = Loaded(stored);
                                kept.KeepsSpaces = true;
                                kept.BindingRegion = "east";
                                Same(problems, $"「{stored}」: 空白を残す列へ「east」", Refusal(kept) == "", stored == "east");
                                kept.BindingRegion = stored;
                                Same(problems, $"「{stored}」: 空白を残す列を戻す", Refusal(kept), "");

                                // 確定値から入力の文字列を作り直す手順は、打ち直したキーを保存済みのキーへ戻さない
                                kept.BindingRegion = "east";
                                kept.KeepsSpaces = false;
                                kept.RevertInput();
                                Same(problems, $"「{stored}」: RevertInput の画面の文字列", kept.BindingRegion, "east");
                                Same(problems, $"「{stored}」: RevertInput の後の断り", Refusal(kept) == "", stored == "east");

                                // 同じ画面の行へ、空白だけ違うキーの行を読み込み直すと、読み込んだキーになる
                                var reloaded = Loaded(stored);
                                var row = new StampMapper().CreateEntity(Loaded("east"), includeRemoved: false);
                                row.RowState = RowState.Unchanged;
                                new StampMapper().ApplyToEditModel(row, reloaded);
                                Same(problems, $"「{stored}」: 読み込み直しの画面の文字列", reloaded.BindingRegion, "east");
                                Same(problems, $"「{stored}」: 読み込み直しのキー", RegionOf(reloaded), RegionOf(Loaded("east")));

                                // もう一度追加する行のキーは、打ったとおりに変換する（保存済みのキーへ戻さない）
                                var added = Loaded(stored);
                                added.MarkAdded();
                                added.BindingRegion = "west";
                                added.BindingRegion = stored;
                                Same(problems, $"「{stored}」: 追加の印の行", RegionOf(added), RegionOf(Loaded("east")));
                            }

                            // ほかの型のキーも、画面に出ていた文字列へ戻せば元のキー
                            foreach (var (what, read, write, other) in new (string, Func<StampEditModel, string>, Action<StampEditModel, string>, string)[]
                            {
                                ("バイナリ", row => row.BindingCode, (row, text) => row.BindingCode = text, "AQIDBQ=="),
                                ("時差つきの日時", row => row.BindingStartedAt, (row, text) => row.BindingStartedAt = text, Utc),
                                ("端数のある日時", row => row.BindingOpenedAt, (row, text) => row.BindingOpenedAt = text, "2026-12-24 10:00:00"),
                                ("端数のある時刻", row => row.BindingSlot, (row, text) => row.BindingSlot = text, "10:00:00"),
                                ("日付", row => row.BindingHeldOn, (row, text) => row.BindingHeldOn = text, "2026-12-25"),
                                ("小数", row => row.BindingRate, (row, text) => row.BindingRate = text, "1.2501"),
                            })
                            {
                                var model = Loaded();
                                var display = read(model);
                                write(model, display);
                                Same(problems, $"{what}: 触らずに書き戻した状態", model.RowState, RowState.Unchanged);
                                write(model, other);
                                Same(problems, $"{what}: 打ち直しの Validate", model.Validate(), false);
                                write(model, "?");
                                write(model, display);
                                Same(problems, $"{what}: 戻した Validate", model.Validate(), true);
                                Same(problems, $"{what}: 戻した断り", Refusal(model), "");
                                Same(problems, $"{what}: 戻した画面の文字列", read(model), display);
                            }

                            // 画面の文字列が値を言い切れない表示（2 桁の年）でも、打ち直して戻せば元のキー
                            var before = CultureInfo.CurrentCulture;
                            var twoDigitYear = (CultureInfo)CultureInfo.InvariantCulture.Clone();
                            twoDigitYear.DateTimeFormat.ShortDatePattern = "yy/MM/dd";
                            CultureInfo.CurrentCulture = twoDigitYear;

                            try
                            {
                                var input = new StampMapper().CreateEditModel(new StampMapper().CreateEntity(Loaded(), includeRemoved: false));
                                input.MarkAdded();
                                input.BindingHeldOn = "1926-12-24";
                                var row = new StampMapper().CreateEntity(input, includeRemoved: false);
                                row.RowState = RowState.Unchanged;
                                var century = new StampMapper().CreateEditModel(row);
                                Same(problems, "2 桁の年: 画面の文字列", century.BindingHeldOn, "26/12/24");
                                century.BindingHeldOn = "27/12/24";
                                Same(problems, "2 桁の年: 打ち直しの Validate", century.Validate(), false);
                                century.BindingHeldOn = "26/12/24";
                                Same(problems, "2 桁の年: 戻した断り", Refusal(century), "");
                                Same(problems, "2 桁の年: 戻したキー", Refusal(century) == "" ? new StampMapper().CreateEntity(century, includeRemoved: true).HeldOn : null, row.HeldOn);
                            }
                            finally
                            {
                                CultureInfo.CurrentCulture = before;
                            }

                            // キーでない列は、画面の文字列を書き戻しても打ったとおりに変換する
                            var memo = Loaded();
                            memo.BindingMemo = "note  ";
                            Same(problems, "キーでない列: 画面の文字列", memo.BindingMemo, "note");
                            Same(problems, "キーでない列: 状態", memo.RowState, RowState.Updated);

                            return problems;
                        }

                        public static List<string> OffsetOnlyEdit()
                        {
                            var problems = new List<string>();
                            var mapper = new StampMapper();

                            var same = Loaded();
                            same.BindingNotedAt = Nine;
                            same.BindingPrice = "1.50";
                            Same(problems, "同じ値の打ち直し", same.RowState, RowState.Unchanged);

                            var model = Loaded();
                            model.BindingNotedAt = Utc;
                            Same(problems, "時差だけの編集", model.RowState, RowState.Updated);
                            Same(problems, "時差だけの編集の実体", IsUtc(mapper.CreateEntity(model, includeRemoved: true)), true);

                            // 組み立ての後に時差だけを打ち直すと、受け入れの後も編集として残る
                            var between = Loaded();
                            between.BindingPrice = "2";
                            var saved = mapper.CreateEntity(between, includeRemoved: true);
                            between.BindingNotedAt = Utc;
                            saved.RowState = RowState.Unchanged;
                            mapper.AcceptSaved(between, saved);
                            Same(problems, "受け入れの間の時差だけの編集", between.RowState, RowState.Updated);
                            Same(problems, "受け入れの間の時差だけの編集の実体", IsUtc(mapper.CreateEntity(between, includeRemoved: true)), true);

                            // 保存フックが時差だけ違う値を書くと、組み立ての後に綴りだけを変えた古い入力はその値に譲る
                            var hooked = Loaded();
                            hooked.BindingPrice = "2";
                            var written = mapper.CreateEntity(hooked, includeRemoved: true);
                            hooked.BindingNotedAt = "2026-12-24 10:00 +09:00";
                            written.NotedAt = mapper.CreateEntity(model, includeRemoved: true).NotedAt;
                            written.RowState = RowState.Unchanged;
                            mapper.AcceptSaved(hooked, written);
                            Same(problems, "保存フックの時差だけの値", hooked.RowState, RowState.Unchanged);
                            Same(problems, "保存フックの時差だけの値の実体", IsUtc(mapper.CreateEntity(hooked, includeRemoved: true)), true);

                            return problems;
                        }

                        public static List<string> LoadedWhileOut()
                        {
                            var problems = new List<string>();
                            var mapper = new StampMapper();

                            StampEntity Row(Action<StampEditModel> change, RowState state)
                            {
                                var input = mapper.CreateEditModel(mapper.CreateEntity(Loaded(), includeRemoved: false));
                                input.MarkAdded();
                                input.BindingMemo = "read";
                                change(input);
                                var row = mapper.CreateEntity(input, includeRemoved: false);
                                row.RowState = state;
                                return row;
                            }

                            foreach (var (what, change, state, sameRow) in new (string, Action<StampEditModel>, RowState, bool)[]
                            {
                                ("同じ行", _ => { }, RowState.Unchanged, true),
                                ("同じ行（キーでない列が違う）", row => row.BindingPrice = "9", RowState.Unchanged, true),
                                ("バイナリが違う", row => row.BindingCode = "AQIDBQ==", RowState.Unchanged, false),
                                ("日時が違う", row => row.BindingStartedAt = "2026-12-25 10:00:00 +09:00", RowState.Unchanged, false),
                                ("時差だけ違う", row => row.BindingStartedAt = Utc, RowState.Unchanged, false),
                                ("文字列が違う", row => row.BindingRegion = "west", RowState.Unchanged, false),
                                ("時刻が違う", row => row.BindingSlot = "10:00:00.1234568", RowState.Unchanged, false),
                                ("小数が違う", row => row.BindingRate = "1.2501", RowState.Unchanged, false),
                                ("基底のメンバーを隠す列が違う", row => row.BindingHasChanges = "8", RowState.Unchanged, false),
                                ("新しい行（キーは同じ）", _ => { }, RowState.Added, false),
                            })
                            {
                                var entity = Row(change, state);

                                foreach (var isOut in new[] { true, false })
                                {
                                    var model = Loaded();
                                    var list = new EditModelCollection<StampEditModel> { model };

                                    if (isOut)
                                    {
                                        list.Remove(model);
                                        Same(problems, $"{what}: 外した行が待つ数", list.RemovedItems.Count, 1);
                                    }

                                    var built = mapper.CreateEntity(model, includeRemoved: true);
                                    model.BeginEdit();
                                    model.BindingPrice = "7";
                                    var where = $"{what}・{(isOut ? "外した行" : "一覧の行")}";
                                    var created = StampEditModel.Created;
                                    var before = (model.BindingMemo, model.BindingRegion, model.RowState);
                                    var refused = false;

                                    try
                                    {
                                        mapper.ApplyToEditModel(entity, model);
                                    }
                                    catch (InvalidOperationException)
                                    {
                                        refused = true;
                                    }

                                    Same(problems, $"{where}: 作った EditModel の数", StampEditModel.Created - created, 0);
                                    Same(problems, $"{where}: 断り", refused, isOut && !sameRow);
                                    Same(problems, $"{where}: 読んだ値", model.BindingMemo, refused ? before.BindingMemo : "read");
                                    Same(problems, $"{where}: 状態", model.RowState, isOut ? RowState.Removed : state);
                                    Same(problems, $"{where}: 行の編集の途中か", model.IsEditing, refused);

                                    if (refused)
                                    {
                                        Same(problems, $"{where}: 断った後の行", (model.BindingMemo, model.BindingRegion, model.RowState), before);

                                        // まだ保存していない削除では、行自身の受け入れも何も変えない
                                        model.AcceptChanges();
                                        Same(problems, $"{where}: 済んでいない削除の受け入れの後", (model.IsEditing, model.BindingPrice, model.RowState), (true, "7", RowState.Removed));

                                        // 断る前に組み立てた削除の記録も、取り消せる行の編集も残っている
                                        model.CancelEdit();
                                        Same(problems, $"{where}: 断った後に取り消した編集", model.BindingPrice, "1.5");
                                        built.IsKeptBySave = false;
                                        model.AcceptChanges();
                                        Same(problems, $"{where}: 断った後に受け入れた、済んだ削除", (model.RowState, list.RemovedItems.Count), (RowState.Removed, 0));
                                        list.Add(model);
                                        Same(problems, $"{where}: 済んだ削除の行の足し直し", model.RowState, RowState.Added);
                                    }
                                }
                            }

                            return problems;
                        }

                        private static bool IsUtc(StampEntity row) =>
                            new StampMapper().CreateEditModel(row).BindingNotedAt.EndsWith("+00:00");
                    }
                }
                """,
        };
}
