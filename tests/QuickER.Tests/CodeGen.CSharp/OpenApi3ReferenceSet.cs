using System.IO;
using System.Reflection;
using Microsoft.CodeAnalysis;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>
/// 生成コードを Microsoft.OpenApi 3.x（Microsoft.AspNetCore.OpenApi 11・net11.0）の参照でコンパイルするときの参照集合
/// </summary>
/// <remarks>
/// <para>
/// テストのプロジェクトは net10.0 で、ホストの参照（<see cref="RuntimeReferenceSet"/>）の Microsoft.OpenApi は 2.x。
/// 生成の OpenApi.g.cs が 3.x でもコンパイルできることを、net11.0 の参照パック 2 つ（Microsoft.NETCore.App.Ref・
/// Microsoft.AspNetCore.App.Ref）・Microsoft.AspNetCore.OpenApi 11・Microsoft.OpenApi 3.x と、テストの出力フォルダの
/// パッケージのアセンブリ（ADO・EF Core・DI など）で組んだ集合で確かめる（<c>CodegenConfig/Judges/OpenApi3Compile.cs</c>）。
/// 出力フォルダのアセンブリは、同じ名前が参照パックにあれば参照パックを採り、Microsoft.OpenApi・Microsoft.AspNetCore.OpenApi と
/// QuickER の物（製品と配布ランタイム）は入れない。
/// </para>
/// <para>
/// パッケージはテストの csproj の PackageDownload が取る。版を書くのは csproj の 1 か所で、パッケージの置き場と版は
/// AssemblyMetadata（<c>QuickER.NuGetPackageRoot</c>・<c>QuickER.OpenApi3.FrameworkVersion</c>・
/// <c>QuickER.OpenApi3.OpenApiVersion</c>）で受ける。ファイルが無ければスキップでなく、restore の案内つきで投げる。
/// </para>
/// <para>
/// 組んだ集合の Microsoft.OpenApi の主版が 3、Microsoft.AspNetCore.OpenApi と System.Runtime の主版が 11 でなければ名指しで投げる。
/// 集合が黙って 2.x・net10 に化けると、3.x の段が 2.x のコンパイルの繰り返しになって何も確かめなくなるため。
/// </para>
/// </remarks>
internal static class OpenApi3ReferenceSet
{
    /// <summary>Microsoft.OpenApi の期待の主版</summary>
    public const int OpenApiMajor = 3;

    /// <summary>Microsoft.AspNetCore.OpenApi と参照パック（System.Runtime）の期待の主版</summary>
    public const int FrameworkMajor = 11;

    /// <summary>参照パックと Microsoft.AspNetCore.OpenApi の TFM のフォルダ名</summary>
    private const string FrameworkFolder = "net11.0";

    /// <summary>出力フォルダから入れないアセンブリ（3.x の物と取り違えないため）</summary>
    private static readonly IReadOnlyList<string> ExcludedHostAssemblies =
    [
        "Microsoft.OpenApi",
        "Microsoft.AspNetCore.OpenApi",
    ];

    private static readonly Lazy<IReadOnlyList<MetadataReference>> References = new(BuildCore);

    /// <summary>参照集合（初回だけ組み立てて確かめる）</summary>
    public static IReadOnlyList<MetadataReference> Build() => References.Value;

    private static IReadOnlyList<MetadataReference> BuildCore()
    {
        var packageRoot = Metadata("QuickER.NuGetPackageRoot");
        var frameworkVersion = Metadata("QuickER.OpenApi3.FrameworkVersion");
        var openApiVersion = Metadata("QuickER.OpenApi3.OpenApiVersion");

        var paths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (
            var package in new[] { "microsoft.netcore.app.ref", "microsoft.aspnetcore.app.ref" }
        )
        {
            var folder = RequireDirectory(
                Path.Combine(packageRoot, package, frameworkVersion, "ref", FrameworkFolder)
            );

            foreach (var file in Directory.EnumerateFiles(folder, "*.dll"))
            {
                paths[Path.GetFileNameWithoutExtension(file)] = file;
            }
        }

        paths["Microsoft.AspNetCore.OpenApi"] = RequireFile(
            Path.Combine(
                packageRoot,
                "microsoft.aspnetcore.openapi",
                frameworkVersion,
                "lib",
                FrameworkFolder,
                "Microsoft.AspNetCore.OpenApi.dll"
            )
        );
        paths["Microsoft.OpenApi"] = RequireFile(
            Path.Combine(
                packageRoot,
                "microsoft.openapi",
                openApiVersion,
                "lib",
                "net8.0",
                "Microsoft.OpenApi.dll"
            )
        );

        RequireMajor(paths, "System.Runtime", FrameworkMajor);
        RequireMajor(paths, "Microsoft.AspNetCore.OpenApi", FrameworkMajor);
        RequireMajor(paths, "Microsoft.OpenApi", OpenApiMajor);

        foreach (var file in Directory.EnumerateFiles(AppContext.BaseDirectory, "*.dll"))
        {
            var name = Path.GetFileNameWithoutExtension(file);

            if (
                paths.ContainsKey(name)
                || ExcludedHostAssemblies.Contains(name, StringComparer.OrdinalIgnoreCase)
                || name.StartsWith("QuickER", StringComparison.OrdinalIgnoreCase)
                || !IsManagedAssembly(file)
            )
            {
                continue;
            }

            paths[name] = file;
        }

        return [.. paths.Values.Select(path => MetadataReference.CreateFromFile(path))];
    }

    /// <summary>テストアセンブリの AssemblyMetadata の値（無い・空なら投げる）</summary>
    private static string Metadata(string key)
    {
        var value = typeof(OpenApi3ReferenceSet)
            .Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .SingleOrDefault(attribute => attribute.Key == key)
            ?.Value;

        return string.IsNullOrWhiteSpace(value)
            ? throw new InvalidOperationException(
                $"テストアセンブリに AssemblyMetadata {key} が無い（tests/QuickER.Tests/QuickER.Tests.csproj の EmbedOpenApi3Packages）"
            )
            : value;
    }

    private static string RequireDirectory(string path) =>
        Directory.Exists(path) ? path : throw Missing(path);

    private static string RequireFile(string path) =>
        File.Exists(path) ? path : throw Missing(path);

    private static InvalidOperationException Missing(string path) =>
        new(
            $"Microsoft.OpenApi 3.x の参照の組のパッケージが無い：{path}"
                + "（tests/QuickER.Tests/QuickER.Tests.csproj の PackageDownload が取る。dotnet restore を流す）"
        );

    /// <summary>アセンブリの主版が期待どおりか（違えば名指しで投げる）</summary>
    private static void RequireMajor(
        IReadOnlyDictionary<string, string> paths,
        string name,
        int expectedMajor
    )
    {
        if (!paths.TryGetValue(name, out var path))
        {
            throw new InvalidOperationException(
                $"Microsoft.OpenApi 3.x の参照の組に {name} が無い"
            );
        }

        var major = AssemblyName.GetAssemblyName(path).Version?.Major;

        if (major != expectedMajor)
        {
            throw new InvalidOperationException(
                $"Microsoft.OpenApi 3.x の参照の組の {name} の主版が {major}（期待 {expectedMajor}）：{path}。"
                    + "集合が 3.x・net11 でないと、3.x のコンパイルの段が何も確かめない"
            );
        }
    }

    /// <summary>ファイルがマネージドのアセンブリか（ネイティブの DLL を参照に入れない）</summary>
    private static bool IsManagedAssembly(string path)
    {
        try
        {
            AssemblyName.GetAssemblyName(path);
            return true;
        }
        catch (BadImageFormatException)
        {
            return false;
        }
    }
}
