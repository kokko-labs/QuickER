using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using QuickER.CodeGen.CSharp.Queries;
using QuickER.CodeGen.UI.Resources;
using QuickER.Model;
using QuickER.Provider;

namespace QuickER.CodeGen.UI;

/// <summary>
/// 名前付きクエリ定義エディタ（マスター・ディテール）の ViewModel
/// </summary>
/// <remarks>
/// 入力の図（<see cref="ErDiagram" />）からエンティティ一覧と既存クエリを取り込み、
/// 編集はすべて複製した <see cref="QueryItemViewModel" /> に対して行う。OK 確定でのみ
/// <see cref="Result" /> に確定リストを設定し、キャンセルは元の定義に一切影響しない。
/// </remarks>
public partial class QueryDefinitionDialogViewModel : ObservableObject
{
    /// <summary>列名解決・条件検証・シグネチャプレビューに使う図のエンティティ一覧（モデル）</summary>
    private readonly IReadOnlyList<Entity> _entities;

    /// <summary>Include の候補の解決に使う図のリレーション一覧（モデル）</summary>
    private readonly IReadOnlyList<Relationship> _relationships;

    /// <summary>列の DB 型表記を中立の型トークンへ変換する関数（型カタログが無ければ null）</summary>
    private readonly Func<string, string?>? _toCanonicalToken;

    /// <summary>確定結果（OK 確定まで null。編集した定義の複製リスト）</summary>
    public List<QueryDefinition>? Result { get; private set; }

    /// <summary>ダイアログを閉じる際に呼ぶアクション（引数は確定可否）</summary>
    public Action<bool>? CloseAction { get; set; }

    /// <summary>図からエンティティ一覧・既存クエリを取り込んで ViewModel を構築する</summary>
    /// <param name="diagram">エンティティと既存クエリを含む ER 図（この参照は変更しない）</param>
    /// <param name="typeCatalog">
    /// 図の方言の型カタログ（列で型付けした行を「なし」へ戻したとき、列の型を中立トークンへ変換するのに使う。null は変換しない）
    /// </param>
    public QueryDefinitionDialogViewModel(ErDiagram diagram, ITypeCatalog? typeCatalog = null)
    {
        ArgumentNullException.ThrowIfNull(diagram);

        _toCanonicalToken = typeCatalog is null
            ? null
            : dataType =>
                typeCatalog.TryParse(dataType, out var canonical)
                    ? CanonicalTypeToken.Format(canonical)
                    : null;
        _entities = diagram.Entities.ToList();
        _relationships = diagram.Relationships.ToList();
        Entities = new ObservableCollection<EntityChoice>(
            _entities.Select(e => new EntityChoice(e.Id, e.TableName))
        );

        foreach (var query in diagram.Queries)
        {
            Queries.Add(
                new QueryItemViewModel(
                    query,
                    _entities,
                    Revalidate,
                    _toCanonicalToken,
                    _relationships
                )
            );
        }

        SelectedQuery = Queries.FirstOrDefault();
        Revalidate();
    }

    /// <summary>編集中のクエリ一覧（マスター）</summary>
    public ObservableCollection<QueryItemViewModel> Queries { get; } = new();

    /// <summary>エンティティ選択ドロップダウンの選択肢</summary>
    public ObservableCollection<EntityChoice> Entities { get; }

    /// <summary>右ペインに表示中のクエリ（未選択は null）</summary>
    [ObservableProperty]
    private QueryItemViewModel? _selectedQuery;

    /// <summary>入力エラーや補助メッセージ（フッタに赤字表示）</summary>
    [ObservableProperty]
    private string _statusMessage = string.Empty;

    /// <summary>OK を実行できるか（全クエリがフォーム検証を満たす）</summary>
    private bool _canOk = true;

    partial void OnSelectedQueryChanged(QueryItemViewModel? value) =>
        RemoveQueryCommand.NotifyCanExecuteChanged();

    /// <summary>クエリを 1 件追加して選択する（既定エンティティは先頭）</summary>
    [RelayCommand]
    private void AddQuery()
    {
        var definition = new QueryDefinition
        {
            EntityId = _entities.FirstOrDefault()?.Id ?? Guid.Empty,
        };
        var item = new QueryItemViewModel(
            definition,
            _entities,
            Revalidate,
            _toCanonicalToken,
            _relationships
        );
        Queries.Add(item);
        SelectedQuery = item;
        Revalidate();
    }

    /// <summary>選択中のクエリを削除する</summary>
    [RelayCommand(CanExecute = nameof(CanRemoveQuery))]
    private void RemoveQuery()
    {
        if (SelectedQuery is null)
        {
            return;
        }

        var index = Queries.IndexOf(SelectedQuery);
        Queries.Remove(SelectedQuery);
        SelectedQuery = Queries.Count == 0 ? null : Queries[Math.Min(index, Queries.Count - 1)];
        Revalidate();
    }

    /// <summary>削除可能か（クエリを選択中）</summary>
    private bool CanRemoveQuery() => SelectedQuery is not null;

    /// <summary>編集結果を確定してダイアログを閉じる（不正時は閉じない）</summary>
    [RelayCommand(CanExecute = nameof(CanOk))]
    private void Ok()
    {
        if (!_canOk)
        {
            return;
        }

        Result = Queries.Select(q => q.ToModel()).ToList();
        CloseAction?.Invoke(true);
    }

    /// <summary>OK 実行可否（フォーム検証結果）</summary>
    private bool CanOk() => _canOk;

    /// <summary>確定せずダイアログを閉じる（元の定義は変更しない）</summary>
    [RelayCommand]
    private void Cancel() => CloseAction?.Invoke(false);

    /// <summary>全クエリを検証し、状態メッセージと OK 可否を更新する</summary>
    /// <remarks>
    /// フォームとしての検証（名前必須・エンティティ必須・射影の DTO/フィールド・条件診断・同一エンティティ内の重複名）の後に、
    /// 生成で必ずエラーになる構造規則（予約名・識別子・メソッド名や DTO 型名の重複・戻り形と実装方式の整合）を
    /// 生成器と同じ <see cref="QueryDefinitionRules.Validate"/> で見る（文言も生成時診断と同じ）。
    /// 型トークンの解決・条件式の型整合のような方言や列の型に依る検証は、生成時診断に委ねる。
    /// </remarks>
    public void Revalidate()
    {
        StatusMessage = FindFirstError() ?? string.Empty;
        _canOk = StatusMessage.Length == 0;
        OkCommand.NotifyCanExecuteChanged();
    }

    /// <summary>最初に見つかったフォーム検証エラー（なければ null）を返す</summary>
    private string? FindFirstError()
    {
        foreach (var query in Queries)
        {
            if (string.IsNullOrWhiteSpace(query.Name))
            {
                return Strings.QueryDialog_Status_NameRequired;
            }

            if (_entities.All(e => e.Id != query.EntityId))
            {
                return Strings.QueryDialog_Status_EntityRequired;
            }

            if (
                query.Returns == QueryReturnShape.Projection
                && (string.IsNullOrWhiteSpace(query.ResultTypeName) || query.Fields.Count == 0)
            )
            {
                return Strings.QueryDialog_Status_ProjectionRequired;
            }

            // スカラー戻り値は簡易 DSL では成立しない（生 SQL / 手動実装 専用）。
            // ラジオ無効化だけでは、選択済みで DSL へ切替・既存定義の読み込みで到達し得るため防御する。
            if (QueryItemViewModel.IsScalarDslConflict(query.Returns, query.Implementation))
            {
                return Strings.QueryDialog_ScalarRequiresSqlOrManual;
            }

            if (!query.IsConditionValid)
            {
                return string.Format(Strings.QueryDialog_Status_ConditionInvalid, query.Name);
            }

            // 生 SQL の未宣言パラメータは実行時に必ず失敗するため OK をブロックする
            // （未使用・複文の警告はインライン表示のみで OK は通す）
            if (!query.IsRawSqlValid)
            {
                return Strings.QueryDialog_Status_RawSqlInvalid;
            }

            if (FindDanglingColumnReference(query) is { } dangling)
            {
                return dangling;
            }

            // 図に合わなくなった Include を選択したまま確定すると、生成が警告してその Include だけを外す
            if (query.HasMissingSelectedInclude)
            {
                return string.Format(Strings.QueryDialog_Status_MissingInclude, query.Name);
            }
        }

        // 同一エンティティ内でのメソッド名重複（前後の空白を除き大文字小文字を区別しない＝SchemaNames の規則）
        var duplicate = Queries
            .GroupBy(q => q.EntityId)
            .SelectMany(sameEntity => sameEntity.GroupBy(q => q.Name, SchemaNames.Comparer))
            .FirstOrDefault(g => g.Count() > 1);

        if (duplicate is not null)
        {
            return string.Format(
                Strings.QueryDialog_Status_DuplicateName,
                SchemaNames.ToStoredForm(duplicate.First().Name)
            );
        }

        return FindFirstRuleViolation();
    }

    /// <summary>
    /// 生成で必ずエラーになる構造規則の最初の違反の文言（なければ null）を返す（判定と文言は生成器と共有）
    /// </summary>
    /// <remarks>
    /// フォームの検証をすべて通った後に呼ぶ（エンティティは実在する前提）。重複の相手には、ダイアログで編集中の
    /// ほかのクエリすべて（保存すると図のクエリ一覧になるもの）を渡す。
    /// </remarks>
    private string? FindFirstRuleViolation()
    {
        var definitions = Queries.Select(query => query.ToModel()).ToList();

        for (var index = 0; index < definitions.Count; index++)
        {
            var definition = definitions[index];
            var entity = _entities.First(e => e.Id == definition.EntityId);
            var others = definitions.Where((_, otherIndex) => otherIndex != index);
            var violations = QueryDefinitionRules.Validate(entity, definition, others, _entities);

            if (violations.Count > 0)
            {
                return violations[0].Text.Format(null);
            }
        }

        return null;
    }

    /// <summary>
    /// クエリが、対象エンティティに存在しない列を参照していれば、その内容を示すエラー文言を返す
    /// </summary>
    /// <remarks>
    /// <para>
    /// 判定は生成時診断（<c>CodeGen_Query_Dangling*</c>）と同じ。並び順と射影フィールドは「対象エンティティの列 ID 集合に無い参照」、
    /// パラメータは図のどの表の列からも型を借りられるので「図に無い列の参照」（<see cref="QueryItemViewModel.ResolvesParameterSource"/>）。
    /// 生成時はそのクエリだけを警告つきで飛ばすため壊れたコードにはならないが、画面では気づけないまま
    /// 確定できてしまう。
    /// </para>
    /// <para>
    /// 参照を自動で外さずエラーにするのは、利用者が意図して選んだ参照を黙って解除しないため
    /// （エンティティを切り替えたときの掃除＝<c>ClearStaleColumnReferences</c> は、参照先が丸ごと
    /// 変わる操作なので別扱い）。列がダイアログの外で消えた図を開いた場合はこちらへ来る。
    /// </para>
    /// </remarks>
    private static string? FindDanglingColumnReference(QueryItemViewModel query)
    {
        var validIds = query.AvailableColumns.Select(column => column.Id).ToHashSet();

        // 表示していない欄（並び順・射影）は書き出さないので、切れた参照があっても確定を止めない
        if (
            query.ShowOrderBy
            && query.OrderBy.Any(ordering => !validIds.Contains(ordering.ColumnId))
        )
        {
            return string.Format(Strings.QueryDialog_Status_DanglingOrderByColumn, query.Name);
        }

        foreach (var field in query.ShowProjection ? query.Fields : [])
        {
            if (field.SourceColumnId is { } fieldColumnId && !validIds.Contains(fieldColumnId))
            {
                return string.Format(
                    Strings.QueryDialog_Status_DanglingFieldColumn,
                    query.Name,
                    field.Name
                );
            }
        }

        foreach (var parameter in query.Parameters)
        {
            if (
                parameter.SourceColumnId is { } parameterColumnId
                && !query.ResolvesParameterSource(parameterColumnId)
            )
            {
                return string.Format(
                    Strings.QueryDialog_Status_DanglingParameterColumn,
                    query.Name,
                    parameter.Name
                );
            }
        }

        return null;
    }
}

/// <summary>エンティティ選択ドロップダウンの選択肢</summary>
/// <param name="Id">エンティティ ID</param>
/// <param name="TableName">表示名（テーブル名）</param>
public sealed record EntityChoice(Guid Id, string TableName);
