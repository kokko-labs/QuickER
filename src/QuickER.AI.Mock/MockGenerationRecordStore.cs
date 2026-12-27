using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using QuickER.AI.Mock.Resources;
using QuickER.Platform;

namespace QuickER.AI.Mock;

/// <summary>モックプロジェクトの生成の記録 1 件（出力フォルダごと）</summary>
/// <param name="OutputDirectory">出力フォルダのフルパス</param>
/// <param name="ProjectName">生成したときのプロジェクト名（比べないビルド出力の位置を決める）</param>
/// <param name="Confirmed">その生成が書いたものの確認が済んでいるか</param>
/// <param name="Baseline">
/// 実行器を動かす前の状態（出力フォルダからの相対パス → 内容のハッシュ）。上の階層で確認の済んだものは <c>../</c> で始まる
/// </param>
internal sealed record MockGenerationRecord(
    string OutputDirectory,
    string ProjectName,
    bool Confirmed,
    IReadOnlyDictionary<string, string> Baseline
);

/// <summary>生成の記録を使えない（読み書きできない・ほかの生成が使っている）。<c>Message</c> は利用者へ見せる文</summary>
internal sealed class MockGenerationRecordException(string message, Exception inner)
    : Exception(message, inner);

/// <summary>モックプロジェクトの生成の記録の置き場所</summary>
/// <remarks>
/// <para>
/// 記録は出力フォルダごとに 1 ファイルで、「実行器を動かす前の状態」と「確認が済んだか」を持つ。実行器を動かす前に書き、
/// 確認が済んだときだけ「済み」にするので、生成がどう終わっても（アプリごと落ちても）、確認の済んでいない生成は未確認のまま残る。
/// </para>
/// <para>
/// ファイルの名前は、出力フォルダのフルパス（大文字小文字と末尾の区切りを区別しない）だけから決める。プロジェクト名は含めない
/// （同じフォルダで名前を変えた生成が、前の生成の記録を見失わないように）。
/// </para>
/// <para>
/// 置き場所は、記録を使う側（<see cref="MockProjectGenerator"/>・<see cref="MockProjectAgentRunner"/>）が省略できない引数で受ける。
/// </para>
/// </remarks>
public sealed class MockGenerationRecordStore
{
    /// <summary>記録の形式の版（違う版の記録は読めないものとして扱う）</summary>
    private const int FormatVersion = 1;

    /// <summary>記録の拡張子</summary>
    private const string RecordExtension = ".json";

    /// <summary>生成の間だけ開いておくファイルの名前</summary>
    private const string LockFileName = "generation.lock";

    /// <summary>共有違反の HRESULT（<c>ERROR_SHARING_VIOLATION</c>）</summary>
    private const int SharingViolation = unchecked((int)0x80070020);

    /// <summary>置き場所を決めて作る（フォルダは使うときに作る）</summary>
    /// <param name="folder">記録を置くフォルダ</param>
    public MockGenerationRecordStore(string folder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        Folder = folder;
    }

    /// <summary>アプリが使う置き場所（<c>%LOCALAPPDATA%\QuickER\mock-generation</c>）</summary>
    public static string DefaultFolder => Path.Combine(AppDataPaths.LocalRoot, "mock-generation");

    /// <summary>記録を置くフォルダ</summary>
    public string Folder { get; }

    /// <summary>生成の間、ほかの生成を始めさせない（戻り値の破棄で放す）</summary>
    /// <remarks>
    /// 出力フォルダごとでなく全体で 1 つにする（入れ子の出力フォルダへの同時の生成も断るため）。ファイルを共有なしで
    /// 開いておくだけなので、アプリごと落ちても残らない。
    /// </remarks>
    /// <exception cref="MockGenerationRecordException">ほかの生成が続いているか、置き場所へ書けない</exception>
    internal IDisposable AcquireLock()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            return new FileStream(
                Path.Combine(Folder, LockFileName),
                FileMode.OpenOrCreate,
                FileAccess.ReadWrite,
                FileShare.None
            );
        }
        catch (IOException ex) when (ex.HResult == SharingViolation)
        {
            throw new MockGenerationRecordException(Strings.Mock_Start_AnotherRunActive, ex);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw Unwritable(ex);
        }
    }

    /// <summary>出力フォルダの記録を読む（無い・読めない・形式が違えば null）</summary>
    /// <param name="outputDirectory">出力フォルダ</param>
    /// <param name="exists">記録のファイルがあるか（あるのに読めないときは true と null）</param>
    internal MockGenerationRecord? Read(string outputDirectory, out bool exists)
    {
        var path = PathFor(outputDirectory);
        exists = AtomicFile.TryReadAllText(path, out var json) != FileReadStatus.Missing;
        return json is null ? null : Parse(json);
    }

    /// <summary>確認の済んでいない記録のうち、出力フォルダが重なるもの（同じ・中・上）</summary>
    /// <param name="outputDirectory">出力フォルダ</param>
    /// <remarks>
    /// 重なりは途中のリンクを実体まで解決して比べる。どのフォルダの記録かを読めない記録は、重なるかを決められないので数えない
    /// （その出力フォルダ自身を選んだときに <see cref="Read"/> が拾う）。
    /// </remarks>
    /// <exception cref="MockGenerationRecordException">記録の一覧を読めない</exception>
    internal IReadOnlyList<MockGenerationRecord> ReadUnconfirmedOverlapping(string outputDirectory)
    {
        try
        {
            return Directory
                .EnumerateFiles(Folder, "*" + RecordExtension)
                .Select(path =>
                    AtomicFile.TryReadAllText(path, out var json) == FileReadStatus.Loaded
                        ? Parse(json!)
                        : null
                )
                .OfType<MockGenerationRecord>()
                .Where(record =>
                    !record.Confirmed
                    && MockProjectFiles.PathsOverlap(record.OutputDirectory, outputDirectory)
                )
                .OrderBy(record => record.OutputDirectory, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (DirectoryNotFoundException)
        {
            return [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw Unwritable(ex);
        }
    }

    /// <summary>記録を書く（同じ出力フォルダの記録は置き換える）</summary>
    /// <param name="record">記録</param>
    /// <exception cref="MockGenerationRecordException">書けない</exception>
    internal void Write(MockGenerationRecord record)
    {
        var file = new RecordFile(
            FormatVersion,
            PathContainment.Normalize(record.OutputDirectory),
            record.ProjectName,
            record.Confirmed,
            new Dictionary<string, string>(record.Baseline)
        );

        try
        {
            Directory.CreateDirectory(Folder);
            AtomicFile.WriteAllText(
                PathFor(record.OutputDirectory),
                JsonSerializer.Serialize(file)
            );
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw Unwritable(ex);
        }
    }

    /// <summary>出力フォルダの記録のファイルのパス</summary>
    private string PathFor(string outputDirectory)
    {
        var key = PathContainment.Normalize(outputDirectory).ToUpperInvariant();
        var name = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
        return Path.Combine(Folder, name + RecordExtension);
    }

    /// <summary>記録を読み取る（形式が違えば null）</summary>
    private static MockGenerationRecord? Parse(string json)
    {
        try
        {
            var file = JsonSerializer.Deserialize<RecordFile>(json);

            if (
                file is not { Version: FormatVersion, Baseline: { } baseline }
                || string.IsNullOrWhiteSpace(file.OutputDirectory)
                || string.IsNullOrWhiteSpace(file.ProjectName)
            )
            {
                return null;
            }

            var hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (var (path, hash) in baseline)
            {
                hashes[path] = hash;
            }

            return new MockGenerationRecord(
                file.OutputDirectory,
                file.ProjectName,
                file.Confirmed,
                hashes
            );
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>置き場所へ書けないときの例外</summary>
    private MockGenerationRecordException Unwritable(Exception inner) =>
        new(string.Format(Strings.Mock_Start_RecordUnwritableFormat, Folder, inner.Message), inner);

    /// <summary>記録のファイルの形</summary>
    private sealed record RecordFile(
        int Version,
        string? OutputDirectory,
        string? ProjectName,
        bool Confirmed,
        Dictionary<string, string>? Baseline
    );
}
