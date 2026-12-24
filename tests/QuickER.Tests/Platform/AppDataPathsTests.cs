using System.IO;
using AwesomeAssertions;
using QuickER.Platform;
using QuickER.Settings;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.Platform;

/// <summary>
/// アプリ設定・作業状態と一時ファイルの置き場所（<see cref="AppDataPaths"/>）の値と、テストのプロセスでの差し替えを固定する
/// </summary>
/// <remarks>
/// <para>
/// 置き場所の算出を QuickER.Platform の外で写さないことは、ソースの規則の表の <c>app-data-path-lookups</c>
/// （<see cref="TestSupport.Guards.SourceRuleTests"/>）が固定する。
/// </para>
/// <para>
/// テストのプロセスの <see cref="AppDataPaths.LocalRoot"/> は差し替わっている（<see cref="AppDataIsolation"/>）ので、
/// 製品の値は、差し替えていない <see cref="AppDataPaths.LocalRootSource"/> から読む。
/// </para>
/// </remarks>
public sealed class AppDataPathsTests
{
    /// <summary>アプリ設定・作業状態の保存先は %LOCALAPPDATA%\QuickER で、ローミングの配下ではない</summary>
    [Fact(
        DisplayName = "LocalRoot は %LOCALAPPDATA%\\QuickER で、ローミング（%APPDATA%）の配下ではない"
    )]
    public void LocalRoot_IsUnderLocalApplicationData()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

        var root = new AppDataPaths.LocalRootSource().Read();

        root.Should().Be(Path.Combine(local, "QuickER"));
        root.Should()
            .NotStartWith(
                roaming + Path.DirectorySeparatorChar,
                "機械固有の作業状態と DPAPI の秘密はローミングで他端末へ複製しない"
            );
    }

    /// <summary>一時ファイルの置き場所は %TEMP%\QuickER</summary>
    [Fact(DisplayName = "TempRoot は %TEMP%\\QuickER")]
    public void TempRoot_IsUnderTempPath()
    {
        AppDataPaths.TempRoot.Should().Be(Path.Combine(Path.GetTempPath(), "QuickER"));
    }

    /// <summary>差し替えは、最初に読む前の 1 回だけ効く（後からの差し替えは、場所を控えた口に届かないので断る）</summary>
    /// <param name="before">差し替えの前にすること</param>
    /// <param name="refusal">断る文の断片（断らなければ null）</param>
    [Theory(DisplayName = "保存先の差し替えは、最初に読む前の 1 回だけ効く")]
    [InlineData("nothing", null)]
    [InlineData("read", "already read")]
    [InlineData("redirect", "already redirected")]
    [InlineData("redirect-read", "already read")]
    public void Redirect_WorksOnlyOnceBeforeFirstRead(string before, string? refusal)
    {
        var source = new AppDataPaths.LocalRootSource();
        var expected = Path.Combine("x:", "second");

        if (before.StartsWith("redirect", StringComparison.Ordinal))
        {
            expected = Path.Combine("x:", "first");
            source.Redirect(expected);
        }

        if (before.EndsWith("read", StringComparison.Ordinal))
        {
            expected = source.Read();
        }

        var redirect = () => source.Redirect(Path.Combine("x:", "second"));

        if (refusal is null)
        {
            redirect.Should().NotThrow();
        }
        else
        {
            redirect.Should().Throw<InvalidOperationException>().WithMessage($"*{refusal}*");
        }

        source.Read().Should().Be(expected, "断った差し替えは値を変えない");
    }

    /// <summary>テストのプロセスの既定の保存先は、初めて起動した PC と同じく「無い」と読め、書くと必ず失敗する</summary>
    /// <remarks>「読めない」と読むと、設定の保存が例外でなく何も書かずに戻り、画面の知らせも変わる。</remarks>
    /// <param name="relativePath">保存先からの相対パス</param>
    [Theory(DisplayName = "テストの既定の保存先は「無い」と読め、書くと必ず失敗する")]
    [InlineData("last_diagram.json")]
    [InlineData("gui-settings.json")]
    [InlineData("connections.json")]
    [InlineData("connection-secrets/x.dat")]
    public void TestProcess_LocalRootReadsAsMissingAndRefusesWrites(string relativePath)
    {
        // 差し替わっていなければ、書く前にここで止まる
        AppDataIsolationFixture.EnsureIsolated();
        var path = Path.Combine(AppDataPaths.LocalRoot, relativePath);
        var settings = new JsonSettingsStore<ProbeSettings>(relativePath);

        AtomicFile.TryReadAllText(path, out _).Should().Be(FileReadStatus.Missing);
        settings.Load();
        settings.LastLoadUnavailable.Should().BeFalse();

        ((Action)(() => AtomicFile.WriteAllText(path, "{}"))).Should().Throw<IOException>();
        ((Action)(() => settings.Save(new ProbeSettings()))).Should().Throw<IOException>();
        Directory.Exists(AppDataPaths.LocalRoot).Should().BeFalse();
    }

    /// <summary>設定ストアの読み書きだけを見るための、中身の無い設定</summary>
    private sealed class ProbeSettings;
}
