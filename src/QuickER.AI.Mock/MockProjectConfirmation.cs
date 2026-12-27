using QuickER.AI.Mock.Resources;

namespace QuickER.AI.Mock;

/// <summary>モックプロジェクトの生成が利用者へ確認を出す時点</summary>
public enum MockProjectConfirmationKind
{
    /// <summary>実行器を動かす前</summary>
    BeforeStart,

    /// <summary>実行器が終わった後の、最終ビルドの前</summary>
    BeforeBuild,
}

/// <summary>確認の一覧の組（宣言の順に並べる）</summary>
public enum MockProjectConfirmationGroup
{
    /// <summary>中を確かめられないもの（リンク・一覧を読めないフォルダ）と、消せなかったビルド出力</summary>
    Unverifiable,

    /// <summary>ビルドや AI の CLI が設定として読むもの</summary>
    Settings,

    /// <summary>中をまとめたフォルダ</summary>
    Folder,

    /// <summary>そのほかのファイル</summary>
    Other,
}

/// <summary>確認の一覧の 1 行</summary>
/// <param name="Path">出力フォルダからの相対パス（区切りは <c>/</c>。上の階層は <c>../</c> で始まる）</param>
/// <param name="Group">並べる組</param>
/// <param name="IsBuildOutput">消せなかったビルド出力（<c>obj</c>・<c>bin</c> の中）か</param>
/// <param name="FileCount">フォルダに 1 行でまとめた件数（まとめた行でなければ null）</param>
/// <param name="ContainsSettings">まとめた中に、ビルドや AI の CLI の設定があるか</param>
/// <param name="ContainsUnverifiable">まとめた中に、リンクか一覧を読めないフォルダがあるか</param>
public sealed record MockProjectConfirmationItem(
    string Path,
    MockProjectConfirmationGroup Group,
    bool IsBuildOutput = false,
    int? FileCount = null,
    bool ContainsSettings = false,
    bool ContainsUnverifiable = false
)
{
    /// <summary>まとめない 1 行を作る</summary>
    /// <param name="path">出力フォルダからの相対パス</param>
    /// <param name="isUnverifiable">リンクか、一覧を読めないフォルダか</param>
    /// <param name="isBuildOutput">消せなかったビルド出力か</param>
    internal static MockProjectConfirmationItem Create(
        string path,
        bool isUnverifiable,
        bool isBuildOutput
    ) =>
        new(
            path,
            isUnverifiable || isBuildOutput ? MockProjectConfirmationGroup.Unverifiable
                : MockProjectBuildBoundary.IsSettings(path) ? MockProjectConfirmationGroup.Settings
                : MockProjectConfirmationGroup.Other,
            isBuildOutput
        );
}

/// <summary>利用者への確認 1 回分</summary>
/// <remarks>
/// 確認の口は時点ごとに分けず、この 1 つの型を渡す（口を 2 つにすると、片方だけ渡し忘れた構成ができる）。
/// </remarks>
/// <param name="Kind">確認を出す時点</param>
/// <param name="Items">一覧（組の順・同じ組の中は名前の順）</param>
/// <param name="ListsWholeFolder">
/// 比べる記録が無く、フォルダにあるものを出したか（<see cref="MockProjectConfirmationKind.BeforeStart"/> だけ）
/// </param>
public sealed record MockProjectConfirmation(
    MockProjectConfirmationKind Kind,
    IReadOnlyList<MockProjectConfirmationItem> Items,
    bool ListsWholeFolder = false
)
{
    /// <summary>一覧を並べて作る</summary>
    /// <param name="kind">確認を出す時点</param>
    /// <param name="items">一覧（順は問わない）</param>
    /// <param name="listsWholeFolder">比べる記録が無く、フォルダにあるものを出したか</param>
    internal static MockProjectConfirmation Create(
        MockProjectConfirmationKind kind,
        IEnumerable<MockProjectConfirmationItem> items,
        bool listsWholeFolder = false
    ) =>
        new(
            kind,
            items
                .OrderBy(item => item.Group)
                .ThenBy(item => item.Path, StringComparer.OrdinalIgnoreCase)
                .ToList(),
            listsWholeFolder
        );

    /// <summary>確認の画面の説明文</summary>
    internal string FormatMessage() =>
        string.Join(
            Environment.NewLine + Environment.NewLine,
            Kind == MockProjectConfirmationKind.BeforeStart ? StartParagraphs() : BuildParagraphs()
        );

    /// <summary>一覧の文字（組ごとの見出しと件数・字下げした行）</summary>
    internal string FormatDetails() =>
        string.Join(
            Environment.NewLine + Environment.NewLine,
            Items
                .GroupBy(item => item.Group)
                .Select(group =>
                    string.Join(
                        Environment.NewLine,
                        group
                            .Select(item => "  " + FormatItem(item))
                            .Prepend(string.Format(HeadingFormat(group.Key), group.Count()))
                    )
                )
        );

    /// <summary>ログに残す一覧（見出しと、1 行に 1 件の相対パス）</summary>
    /// <param name="heading">見出し</param>
    internal string FormatLog(string heading) =>
        "\n" + heading + "\n" + string.Concat(Items.Select(item => "  " + item.Path + "\n"));

    /// <summary>始める前の確認の段落</summary>
    private IEnumerable<string> StartParagraphs()
    {
        yield return Strings.Mock_StartConfirm_Intro;
        yield return ListsWholeFolder
            ? Strings.Mock_StartConfirm_WholeFolder
            : Strings.Mock_StartConfirm_Changes;

        if (Items.Any(item => item.FileCount is not null))
        {
            yield return ListsWholeFolder
                ? Strings.Mock_StartConfirm_FoldersInWholeFolder
                : Strings.Mock_StartConfirm_FoldersInChanges;
        }

        yield return Strings.Mock_StartConfirm_Question;
    }

    /// <summary>最終ビルドの前の確認の段落</summary>
    private IEnumerable<string> BuildParagraphs()
    {
        yield return Strings.Mock_BuildConfirm_Intro;

        if (Items.Any(item => item.Group != MockProjectConfirmationGroup.Unverifiable))
        {
            yield return Strings.Mock_BuildConfirm_Files;
        }

        if (
            Items.Any(item =>
                item is { Group: MockProjectConfirmationGroup.Unverifiable, IsBuildOutput: false }
            )
        )
        {
            yield return Strings.Mock_BuildConfirm_Links;
        }

        if (Items.Any(item => item.IsBuildOutput))
        {
            yield return Strings.Mock_BuildConfirm_BuildOutputs;
        }

        yield return Strings.Mock_BuildConfirm_Question;
    }

    /// <summary>組の見出しの書式</summary>
    private static string HeadingFormat(MockProjectConfirmationGroup group) =>
        group switch
        {
            MockProjectConfirmationGroup.Unverifiable =>
                Strings.Mock_Confirm_GroupUnverifiableFormat,
            MockProjectConfirmationGroup.Settings => Strings.Mock_Confirm_GroupSettingsFormat,
            MockProjectConfirmationGroup.Folder => Strings.Mock_Confirm_GroupFoldersFormat,
            _ => Strings.Mock_Confirm_GroupOthersFormat,
        };

    /// <summary>1 行の文字（区切りは画面のほかの一覧と同じ <c>\</c>）</summary>
    private static string FormatItem(MockProjectConfirmationItem item)
    {
        var path = item.Path.Replace('/', '\\');

        if (item.FileCount is not { } count)
        {
            return path;
        }

        var notes = new List<string> { string.Format(Strings.Mock_Confirm_FileCountFormat, count) };

        if (item.ContainsSettings)
        {
            notes.Add(Strings.Mock_Confirm_ContainsSettings);
        }

        if (item.ContainsUnverifiable)
        {
            notes.Add(Strings.Mock_Confirm_ContainsLinks);
        }

        return string.Format(
            Strings.Mock_Confirm_FolderFormat,
            path + '\\',
            string.Join(Strings.Mock_Confirm_NoteSeparator, notes)
        );
    }
}
