using System.Globalization;
using QuickER.Db.UI.Resources;
using QuickER.Gui.Abstractions;
using QuickER.Provider;

namespace QuickER.Db.UI;

/// <summary>SQL のファイルの保存先を選ばせて書き、結果を知らせる</summary>
/// <remarks>同期スクリプトと、外れたままの制約を戻す SQL の保存が使う。書けなければモーダルで知らせる（既存のファイルは元のまま）。</remarks>
/// <param name="dialogs">結果の知らせの表示先</param>
/// <param name="files">保存先を選ぶダイアログ</param>
internal sealed class SqlFileSaver(IDialogService dialogs, IFileDialogService files)
{
    /// <summary>ファイルに書く文を英語（resx の中立）で組み立てる</summary>
    /// <remarks>
    /// 呼び出しの間だけ UI 言語を中立にする（同じ図と DB からは、表示言語に依らず同じファイルを書く）。渡す処理に <c>await</c> や
    /// ダイアログをはさまない。
    /// </remarks>
    /// <param name="compose">組み立ての処理</param>
    public static T InEnglish<T>(Func<T> compose)
    {
        var previousUICulture = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;

        try
        {
            return compose();
        }
        finally
        {
            CultureInfo.CurrentUICulture = previousUICulture;
        }
    }

    /// <summary>保存先を選ばせ、選ばれたら書く</summary>
    /// <param name="defaultFileName">既定のファイル名</param>
    /// <param name="write">選ばれたパスへ書く処理</param>
    public void Save(string defaultFileName, Action<string> write)
    {
        var picked = files.PickSaveFile(
            Strings.SchemaSync_SqlFileFilter,
            DdlScriptFile.Extension.TrimStart('.'),
            defaultFileName
        );

        if (picked is null)
        {
            return;
        }

        try
        {
            write(picked.Path);
        }
        catch (Exception ex)
        {
            dialogs.ShowError(
                Strings.SchemaSync_SaveFailedMessage + "\n" + ex.Message,
                Strings.Common_Error
            );
            return;
        }

        dialogs.ShowInformation(
            string.Format(Strings.SchemaSync_SaveSucceeded, picked.Path),
            Strings.Common_Complete
        );
    }
}
