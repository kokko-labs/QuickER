using System;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>グラフ保存の総当たりの答えを、1 組 1 行で書き出す先</summary>
/// <remarks>
/// <para>
/// 環境変数 <see cref="Variable"/> にフォルダを指定したときだけ、網ごとに 1 つの圧縮ファイル（<c>{網の名前}.tsv.gz</c>）へ書く。
/// 指定しなければ、行の文字列も組み立てない。書く順を変える作業で、変える前と後の 2 つのフォルダを比べ、
/// 答えの変わった組を 1 つずつ名指しするために使う（既知の失敗の要約値は、変わったことだけが分かり、どの組かは分からない）。
/// </para>
/// <para>
/// 行はタブで区切り、1 列目が組の名前（実装先と規則を含む）、2 列目が答え、3 列目がフックの順で、4 列目からは調べるための控えになる。
/// 同じ名前の組が 2 回流れる網もあるので、比べる側は同じ名前の行を出た順に対応させる。
/// </para>
/// </remarks>
internal sealed class SaveAnswerLog : IDisposable
{
    /// <summary>書き出すフォルダを指定する環境変数</summary>
    public const string Variable = "QUICKER_SAVE_ANSWERS_DIR";

    private readonly StreamWriter? _writer;

    private SaveAnswerLog(StreamWriter? writer) => _writer = writer;

    /// <summary>網の書き出し先を開く（環境変数が無ければ、何も書かない）</summary>
    /// <param name="net">網の名前（ファイル名に使う。同じ実行の中で 1 度だけ開く）</param>
    public static SaveAnswerLog Open(string net)
    {
        if (Environment.GetEnvironmentVariable(Variable) is not { Length: > 0 } folder)
        {
            return new SaveAnswerLog(null);
        }

        Directory.CreateDirectory(folder);
        var file = File.Create(Path.Combine(folder, $"{net}.tsv.gz"));

        return new SaveAnswerLog(
            new StreamWriter(
                new GZipStream(file, CompressionLevel.Fastest),
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)
            )
            {
                NewLine = "\n",
            }
        );
    }

    /// <summary>1 組の答えを書く</summary>
    /// <param name="line">組の名前・答え・フックの順・控え（書き出すときだけ呼ぶ）</param>
    public void Write(Func<(string Case, string Answer, string Hooks, string Note)> line)
    {
        if (_writer is null)
        {
            return;
        }

        var (name, answer, hooks, note) = line();
        _writer.WriteLine($"{name}\t{answer}\t{hooks}\t{note}");
    }

    public void Dispose() => _writer?.Dispose();
}
