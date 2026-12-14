using System.Diagnostics;
using System.Diagnostics.Tracing;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

namespace QuickER.Tests.TestSupport;

/// <summary>テストの型の静的な初期化が走らせた製品のメソッド 1 つ（アセンブリの名前・型の完全な名前・メソッドの名前）</summary>
/// <param name="Assembly">メソッドを持つアセンブリの名前</param>
/// <param name="Type">型の完全な名前（入れ子の型は <c>+</c> でつなぐ）</param>
/// <param name="Method">メソッドの名前</param>
public sealed record ProductMethodCall(string Assembly, string Type, string Method)
{
    /// <summary>コンストラクタ・getter・setter・record の生成メンバーか（値を組み立てるだけの部品＝POCO として数えない）</summary>
    /// <remarks>
    /// 製品の型の静的な初期化（<c>.cctor</c> と、その中のラムダ <c>&lt;.cctor&gt;</c>）もここに入れる。どのテストが最初に型を
    /// 触っても製品の側で 1 回だけ走るもので、テストの表の作りでは避けられないため。
    /// </remarks>
    public bool IsConstructionOrAccessor =>
        Method is ".ctor" or ".cctor" or "Equals" or "GetHashCode" or "ToString" or "PrintMembers"
        || Method.StartsWith("get_", StringComparison.Ordinal)
        || Method.StartsWith("set_", StringComparison.Ordinal)
        || Method.StartsWith("op_", StringComparison.Ordinal)
        || Method.StartsWith("<.ctor>", StringComparison.Ordinal)
        || Method.StartsWith("<.cctor>", StringComparison.Ordinal)
        || Method.StartsWith("<Clone>", StringComparison.Ordinal)
        || Method == "Deconstruct";

    /// <summary>照合と失敗の文に使う 1 行の表記（アセンブリ: 型::メソッド）</summary>
    public override string ToString() => $"{Assembly}: {Type}::{Method}";
}

/// <summary>静的な初期化を走らせたテストの型と、その間に初めて JIT された製品のメソッド</summary>
/// <param name="InitializedType">静的な初期化を走らせたテストの型の完全な名前</param>
/// <param name="Call">製品のメソッド</param>
public sealed record StaticInitializationCall(string InitializedType, ProductMethodCall Call);

/// <summary>
/// テストの型の静的な初期化が走らせる製品のメソッドを、新しい読み込みの文脈に読み直して JIT のイベントで集める探針
/// </summary>
/// <remarks>
/// <para>
/// 変異テスト（Stryker.NET）はテストのプロセスを変異ごとに作り直さないので、テストの表の静的な初期化が製品のコードを走らせると、
/// 最初に表を触ったときの変異の下の値（か型の初期化の失敗）がプロセスの寿命のあいだ残り、後の変異の結果を変える
/// （tests/QuickER.Tests/TestSupport/CLAUDE.md「変異テスト（Stryker.NET）」）。この探針はその形を普段の CI で見つける。
/// </para>
/// <para>
/// 新しい collectible な <see cref="AssemblyLoadContext"/> にテストのアセンブリと製品の QuickER.* を読み直し、選んだ型の静的な
/// 初期化を 1 つずつ走らせる。読み直した製品のメソッドは必ず初めて JIT されるので、同じプロセスでほかのテストが先に走らせた
/// メソッドに隠れない。同じ製品のメソッドを 2 つの型が走らせたときは、先に初期化した型にだけ数える。ほかのテストの JIT と区別
/// できず、型の初期化がプロセスの全体の状態を変えることもあるので、テストは子のプロセスで流す（<see cref="RunInChildProcess"/>）。
/// </para>
/// <para>
/// JIT のイベント（<c>Microsoft-Windows-DotNETRuntime</c> の JIT のキーワード）は別のスレッドで遅れて届くが、同じスレッドの
/// イベントは起きた順に届く。そこで型ごとの初期化の前に、名前に型の番号を持つ動的なメソッドを作って呼び（その JIT のイベントが
/// 区切りになる）、最後の区切りが届くまで待つ。インライン化されたメソッドは JIT されないので、製品のアセンブリが最適化なし
/// （Debug）でなければ断る。初期化が投げた型は、投げるまでに走らせたメソッドを数える。
/// </para>
/// </remarks>
public static class StaticInitializationProbe
{
    /// <summary>変異させる範囲のアセンブリ（休止中でない stryker の設定の project。ParityTests の行が設定と照合する）</summary>
    public static IReadOnlyList<string> MutatedAssemblies { get; } =
    ["QuickER.Model", "QuickER.Provider", "QuickER.CodeGen.CSharp"];

    /// <summary>区切りの動的なメソッドの名前の前置き（後ろに型の番号）</summary>
    private const string MarkerPrefix = "QuickERStaticInitializationMarker:";

    /// <summary>最後の区切りの JIT のイベントを待つ上限</summary>
    private static readonly TimeSpan MarkerTimeout = TimeSpan.FromSeconds(60);

    /// <summary>テストのアセンブリの選んだ型の静的な初期化が走らせた製品のメソッド（型の名前の序数の順・型の中は JIT された順）</summary>
    /// <param name="assemblyPath">テストのアセンブリのパス（同じフォルダから製品の QuickER.* を読み直す）</param>
    /// <param name="include">
    /// 初期化を走らせる型か（読み直したアセンブリの型を受ける。静的な初期化を持つ、ジェネリックの定義でない、名前に <c>&lt;</c> を
    /// 含まない型だけが渡る）
    /// </param>
    public static IReadOnlyList<StaticInitializationCall> Run(
        string assemblyPath,
        Func<Type, bool> include
    )
    {
        var context = new ProbeLoadContext(Path.GetDirectoryName(assemblyPath)!);

        try
        {
            var types = LoadableTypes(context.LoadFromAssemblyPath(assemblyPath))
                .Where(type =>
                    type.TypeInitializer is not null
                    && !type.ContainsGenericParameters
                    && !type.FullName!.Contains('<', StringComparison.Ordinal)
                    && include(type)
                )
                .OrderBy(type => type.FullName, StringComparer.Ordinal)
                .ToList();
            using var listener = new JitListener();

            for (var index = 0; index < types.Count; index++)
            {
                Mark(index);

                try
                {
                    RuntimeHelpers.RunClassConstructor(types[index].TypeHandle);
                }
                catch (TypeInitializationException)
                {
                    // 投げるまでに走らせたメソッドは区切りの間に残っている
                }
            }

            Mark(types.Count);

            if (!listener.WaitFor(MarkerPrefix + types.Count, MarkerTimeout))
            {
                throw new InvalidOperationException(
                    $"最後の区切りの JIT のイベントが {MarkerTimeout.TotalSeconds} 秒で届かなかった"
                );
            }

            var products = context
                .Assemblies.Where(loaded => IsProductAssemblyName(loaded.GetName().Name))
                .ToList();
            RequireUnoptimized(products);

            return [.. Attribute(listener.Snapshot(), types, products)];
        }
        finally
        {
            context.Unload();
        }
    }

    /// <summary>
    /// 探針を使えないときにガードを飛ばす理由（製品のアセンブリのどれかが Stryker の計装を持つか、変異させる範囲のアセンブリが
    /// 最適化つきで作られている。どちらでもなければ null）
    /// </summary>
    /// <remarks>
    /// <para>
    /// Stryker の計装（注入した <c>Stryker…</c> の名前空間の型）：子のプロセスが計装したアセンブリと Stryker の環境（流す変異の番号の
    /// 受け渡し・カバレッジの受け渡し）を受け継ぐので、カバレッジの記録を乱し（テストのサーバーのカバレッジの中継が壊れ、そのサーバーの
    /// 後のテストがどれも時間切れになる）、計装したアセンブリが最適化つきなら探針が断って初回のテストの実行ごと止まる。計装を見るのは
    /// 変異させる範囲（<see cref="MutatedAssemblies"/>）に限らず、テストのアセンブリの隣の製品の QuickER.* の全部
    /// （<see cref="InstrumentedProduct"/>）。休止中の範囲や範囲に無いプロジェクトを変異させる実行でも、子のプロセスを起動しない。
    /// </para>
    /// <para>
    /// 最適化つき（Release＝release.yml のビルド）：インライン化されたメソッドは JIT されないので、探針は見落とす。子のプロセスを
    /// 起動する前に親で判定して飛ばす。子の中の判定（<see cref="RequireUnoptimized"/>）は、読み直した製品の QuickER.* を全部見る
    /// 広い守りとして残す（ここは変異させる範囲のアセンブリだけを見る）。
    /// </para>
    /// <para>
    /// ガードが見るのはテストの表の作りで、変異と構成に依らないので、普段の CI（Debug）でだけ流す。普段の CI が構成を指定しない
    /// ことは <c>WorkflowGuardTests</c> が固定する。
    /// </para>
    /// </remarks>
    public static string? SkipReason()
    {
        if (InstrumentedProduct(ProductFilesBeside(AppContext.BaseDirectory)) is { } instrumented)
        {
            return $"{instrumented} が変異テストの計装を持つ（ガードは普段の CI でだけ流す）";
        }

        foreach (var name in MutatedAssemblies)
        {
            var assembly = Assembly.Load(name);

            if (IsOptimized(assembly))
            {
                return $"{name} が最適化つき（Release）で作られている（探針は最適化なしのビルドでだけ使える。ガードは普段の CI でだけ流す）";
            }
        }

        return null;
    }

    /// <summary>ファイルのうち、最初に見つかった Stryker の計装を持つ製品のアセンブリの名前（無ければ null）</summary>
    /// <remarks>
    /// <para>
    /// 製品のアセンブリかはメタデータのアセンブリの名前で決める（<see cref="IsProductAssemblyName"/>）。テストのアセンブリは計装されない
    /// ので見ない。計装は、Stryker が注入する型（名前空間が <c>Stryker</c> で始まる型か <c>MutantControl</c>）の定義があるかで見る。
    /// </para>
    /// <para>
    /// ファイルのメタデータだけを読み、アセンブリを読み込まない。読み込むと、テストのプロセスへ使わない製品のアセンブリ
    /// （ランタイムのパッケージ・WPF の機能）を入れることになり、deps.json に無い古いファイルが出力に残っていると読み込みの例外で
    /// ガード全体が落ちる。メタデータを持たないファイルとアセンブリでないモジュールは数えない。
    /// </para>
    /// </remarks>
    /// <param name="paths">調べるファイル</param>
    internal static string? InstrumentedProduct(IEnumerable<string> paths)
    {
        foreach (var path in paths)
        {
            using var stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete
            );
            using var pe = new PEReader(stream);

            if (!HasAssemblyMetadata(pe))
            {
                continue;
            }

            var reader = pe.GetMetadataReader();
            var name = reader.GetString(reader.GetAssemblyDefinition().Name);

            if (!IsProductAssemblyName(name))
            {
                continue;
            }

            var instrumented = reader
                .TypeDefinitions.Select(reader.GetTypeDefinition)
                .Any(type =>
                    reader.GetString(type.Namespace).StartsWith("Stryker", StringComparison.Ordinal)
                    || reader.GetString(type.Name) == "MutantControl"
                );

            if (instrumented)
            {
                return name;
            }
        }

        return null;
    }

    /// <summary>ファイルがアセンブリのメタデータを持つか（PE として読め、メタデータがあり、アセンブリの定義を持つ）</summary>
    /// <param name="pe">ファイルの PE の読み手</param>
    private static bool HasAssemblyMetadata(PEReader pe)
    {
        try
        {
            return pe.HasMetadata && pe.GetMetadataReader().IsAssembly;
        }
        catch (BadImageFormatException)
        {
            return false;
        }
    }

    /// <summary>製品のアセンブリの名前か（<c>QuickER.</c> で始まり、<c>QuickER.Tests</c> で始まらない）</summary>
    /// <param name="name">アセンブリの名前</param>
    private static bool IsProductAssemblyName(string? name) =>
        name is not null
        && name.StartsWith("QuickER.", StringComparison.Ordinal)
        && !name.StartsWith("QuickER.Tests", StringComparison.Ordinal);

    /// <summary>フォルダにある製品のアセンブリのファイル（名前の序数順）</summary>
    /// <param name="directory">テストのアセンブリのフォルダ</param>
    private static IEnumerable<string> ProductFilesBeside(string directory) =>
        Directory
            .EnumerateFiles(directory, "QuickER.*.dll")
            .Where(path => IsProductAssemblyName(Path.GetFileNameWithoutExtension(path)))
            .Order(StringComparer.Ordinal);

    /// <summary>アセンブリが JIT の最適化つきで作られているか（<see cref="DebuggableAttribute.IsJITOptimizerDisabled"/> が真でない）</summary>
    private static bool IsOptimized(Assembly assembly) =>
        assembly.GetCustomAttribute<DebuggableAttribute>() is not { IsJITOptimizerDisabled: true };

    /// <summary>子のプロセスへ結果を書く先を渡す環境変数</summary>
    public const string OutputVariable = "QUICKER_STATIC_INIT_PROBE_OUTPUT";

    /// <summary>子のプロセスを待つ上限</summary>
    private static readonly TimeSpan ChildTimeout = TimeSpan.FromMinutes(10);

    /// <summary>
    /// テストのアセンブリを子のプロセスで起動して入口のテストだけを流し、その静的な初期化を持つ型の全部の結果を読む
    /// </summary>
    /// <param name="assemblyPath">テストのアセンブリのパス</param>
    /// <param name="entryTestMethod">子のプロセスで流す入口のテスト（<see cref="WriteForChild"/> を呼ぶもの）の完全な名前</param>
    /// <remarks>
    /// <para>
    /// テストの型の静的な初期化には、WPF・窓・キーの状態など、プロセスの全体の状態を変えるものがある（同じプロセスで全部の型を初期化
    /// すると、窓のアクティブを見る GUI のテストがまとめて落ちた）。子のプロセスに閉じ込めれば、親のプロセスのテストに影響せず、
    /// 親のほかのテストの JIT もイベントに混ざらない。
    /// </para>
    /// <para>
    /// 子のプロセスには、変異テストの起動スクリプトが立てる絞り込みの変数（<c>commandLineOptions__</c> で始まるもの）を渡さない
    /// （入口のテストの絞り込みと重なって、入口のテストが流れなくなる）。
    /// </para>
    /// </remarks>
    public static IReadOnlyList<StaticInitializationCall> RunInChildProcess(
        string assemblyPath,
        string entryTestMethod
    )
    {
        using var temp = new TestTempFolder();
        var output = Path.Combine(temp.Path, "static-initialization-calls.tsv");
        var startInfo = new ProcessStartInfo("dotnet")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        startInfo.ArgumentList.Add(assemblyPath);
        startInfo.ArgumentList.Add("--filter-method");
        startInfo.ArgumentList.Add(entryTestMethod);

        foreach (
            var name in startInfo
                .Environment.Keys.Where(name =>
                    name.StartsWith("commandLineOptions__", StringComparison.OrdinalIgnoreCase)
                )
                .ToList()
        )
        {
            startInfo.Environment.Remove(name);
        }

        startInfo.Environment[OutputVariable] = output;

        using var process =
            Process.Start(startInfo)
            ?? throw new InvalidOperationException("探針の子のプロセスを起動できなかった");
        var standardOutput = process.StandardOutput.ReadToEndAsync();
        var standardError = process.StandardError.ReadToEndAsync();

        if (!process.WaitForExit(ChildTimeout))
        {
            process.Kill(entireProcessTree: true);

            throw new InvalidOperationException(
                $"探針の子のプロセスが {ChildTimeout.TotalMinutes} 分で終わらなかった"
            );
        }

        if (process.ExitCode != 0 || !File.Exists(output))
        {
            throw new InvalidOperationException(
                $"探針の子のプロセスが結果を書かなかった（終了コード {process.ExitCode}）\n"
                    + standardOutput.Result
                    + standardError.Result
            );
        }

        return
        [
            .. File.ReadAllLines(output)
                .Where(line => line.Length > 0)
                .Select(line => line.Split('\t'))
                .Select(fields => new StaticInitializationCall(
                    fields[0],
                    new ProductMethodCall(fields[1], fields[2], fields[3])
                )),
        ];
    }

    /// <summary>
    /// 子のプロセスの入口：<see cref="OutputVariable"/> があれば、テストのアセンブリの静的な初期化を持つ型を全部初期化した結果を書く
    /// （無ければ何もしない＝普段の実行では 1 件の合格）
    /// </summary>
    /// <param name="assemblyPath">テストのアセンブリのパス</param>
    /// <param name="separate">
    /// ほかの型と別の読み込みの文脈で初期化する型か（自己検査の証人の型。先にほかの型が同じ製品のメソッドを JIT すると、証人に数えられ
    /// ない）。省略すると全部を 1 つの文脈で初期化する
    /// </param>
    public static void WriteForChild(string assemblyPath, Func<Type, bool>? separate = null)
    {
        var output = Environment.GetEnvironmentVariable(OutputVariable);

        if (string.IsNullOrEmpty(output))
        {
            return;
        }

        var isSeparate = separate ?? (_ => false);

        File.WriteAllLines(
            output,
            Run(assemblyPath, type => !isSeparate(type))
                .Concat(separate is null ? [] : Run(assemblyPath, isSeparate))
                .Select(call =>
                    string.Join(
                        '\t',
                        call.InitializedType,
                        call.Call.Assembly,
                        call.Call.Type,
                        call.Call.Method
                    )
                )
        );
    }

    /// <summary>変異させる範囲のメソッドのうち、コンストラクタ・getter・setter・record の生成メンバーでないもの（振る舞い）</summary>
    /// <param name="calls">探針の結果</param>
    public static IReadOnlyList<StaticInitializationCall> MutatedBehaviors(
        IEnumerable<StaticInitializationCall> calls
    ) =>
        [
            .. calls.Where(call =>
                MutatedAssemblies.Contains(call.Call.Assembly)
                && !call.Call.IsConstructionOrAccessor
            ),
        ];

    /// <summary>見つけた振る舞いを既知の一覧と照合する（一覧に無い振る舞いは、それを走らせた型を添えて名指しする）</summary>
    /// <param name="calls">見つけた振る舞い（<see cref="MutatedBehaviors"/>）</param>
    /// <param name="known">既知の一覧（振る舞いの 1 行の表記と理由）</param>
    public static void AssertMatchesKnown(
        IReadOnlyList<StaticInitializationCall> calls,
        IReadOnlyList<(string Call, string Reason)> known
    )
    {
        var types = calls
            .GroupBy(call => call.Call.ToString(), StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First().InitializedType);

        GuardKnownList.AssertMatches(
            types.ToDictionary(pair => pair.Key, _ => 1),
            known.Select(entry => (entry.Call, 1)),
            (call, _) => call,
            "表の静的な初期化で製品の関数を呼ばず、行を流すときに呼ぶか値で書く（tests/QuickER.Tests/TestSupport/CLAUDE.md「変異テスト（Stryker.NET）」）",
            describeUnexpected: (call, _) => $"{call}（初期化した型 {types[call]}）",
            sortLines: true
        );
    }

    /// <summary>区切りのイベントで型ごとに分け、製品のメソッドを型に付ける（同じ型の中の重複は 1 つにする）</summary>
    private static IEnumerable<StaticInitializationCall> Attribute(
        IReadOnlyList<(string Type, string Method)> jitted,
        IReadOnlyList<Type> types,
        IReadOnlyList<Assembly> products
    )
    {
        var current = -1;
        var seen = new HashSet<ProductMethodCall>();

        foreach (var (type, method) in jitted)
        {
            if (method.StartsWith(MarkerPrefix, StringComparison.Ordinal))
            {
                current = int.Parse(
                    method[MarkerPrefix.Length..],
                    System.Globalization.CultureInfo.InvariantCulture
                );
                seen.Clear();
                continue;
            }

            if (
                current < 0
                || current >= types.Count
                || Resolve(products, type, method) is not { } call
                || !seen.Add(call)
            )
            {
                continue;
            }

            yield return new StaticInitializationCall(types[current].FullName!, call);
        }
    }

    /// <summary>名前に番号を持つ動的なメソッドを作って呼ぶ（その JIT のイベントが区切りになる）</summary>
    private static void Mark(int index)
    {
        var marker = new DynamicMethod(MarkerPrefix + index, null, Type.EmptyTypes);
        marker.GetILGenerator().Emit(OpCodes.Ret);
        marker.CreateDelegate<Action>()();
    }

    /// <summary>アセンブリの型（読めない型は除く）</summary>
    private static IEnumerable<Type> LoadableTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            return exception.Types.OfType<Type>();
        }
    }

    /// <summary>JIT された型の名前を、読み直した製品のアセンブリで引く（製品の手で書いた型でなければ null）</summary>
    /// <remarks>
    /// 名前が <c>&lt;</c> で始まる型（コレクション式の <c>&lt;&gt;z__ReadOnlyArray`1</c>・<c>&lt;PrivateImplementationDetails&gt;</c>）は
    /// コンパイラが作る型で、変異させるソースを持たないので数えない。製品の型の中のラムダ（<c>ConstraintNames+&lt;&gt;c</c>）は
    /// 入れ子の型なので数える。
    /// </remarks>
    private static ProductMethodCall? Resolve(
        IReadOnlyList<Assembly> products,
        string typeName,
        string method
    )
    {
        // ジェネリックの型は実引数を角括弧で後ろに書くので、外して引く
        var bracket = typeName.IndexOf('[', StringComparison.Ordinal);
        var bareName = bracket > 0 ? typeName[..bracket] : typeName;

        if (bareName.StartsWith('<'))
        {
            return null;
        }

        foreach (var product in products)
        {
            if (product.GetType(bareName) is not null)
            {
                return new ProductMethodCall(product.GetName().Name!, bareName, method);
            }
        }

        return null;
    }

    /// <summary>製品のアセンブリが JIT の最適化なし（インライン化しない）で作られていることを確かめる</summary>
    private static void RequireUnoptimized(IEnumerable<Assembly> products)
    {
        var optimized = products
            .Where(IsOptimized)
            .Select(product => product.GetName().Name)
            .ToList();

        if (optimized.Count > 0)
        {
            throw new InvalidOperationException(
                "製品のアセンブリが最適化つき（Release）で作られていると、インライン化されたメソッドが JIT されずに見落とすので探針は使えない: "
                    + string.Join(", ", optimized)
            );
        }
    }

    /// <summary>テストのアセンブリと製品の QuickER.* を同じフォルダから読み直す文脈（ほかは既定の文脈のものを使う）</summary>
    private sealed class ProbeLoadContext(string directory)
        : AssemblyLoadContext("static-initialization-probe", isCollectible: true)
    {
        protected override Assembly? Load(AssemblyName assemblyName)
        {
            var name = assemblyName.Name ?? "";

            if (!name.StartsWith("QuickER", StringComparison.Ordinal))
            {
                return null;
            }

            var path = Path.Combine(directory, name + ".dll");

            return File.Exists(path) ? LoadFromAssemblyPath(path) : null;
        }
    }

    /// <summary>JIT の開始のイベント（型の名前とメソッドの名前）を届いた順に覚える</summary>
    private sealed class JitListener : EventListener
    {
        private readonly List<(string Type, string Method)> _jitted = [];
        private readonly HashSet<string> _markers = new(StringComparer.Ordinal);

        protected override void OnEventSourceCreated(EventSource eventSource)
        {
            if (eventSource.Name == "Microsoft-Windows-DotNETRuntime")
            {
                // JIT のキーワード（0x10）
                EnableEvents(eventSource, EventLevel.Verbose, (EventKeywords)0x10);
            }
        }

        protected override void OnEventWritten(EventWrittenEventArgs eventData)
        {
            if (
                eventData.EventName is not { } eventName
                || !eventName.StartsWith("MethodJittingStarted", StringComparison.Ordinal)
                || eventData.Payload is null
                || eventData.PayloadNames is null
            )
            {
                return;
            }

            var type =
                eventData.Payload[eventData.PayloadNames.IndexOf("MethodNamespace")] as string;
            var method = eventData.Payload[eventData.PayloadNames.IndexOf("MethodName")] as string;

            lock (_jitted)
            {
                _jitted.Add((type ?? "", method ?? ""));

                if (method?.StartsWith(MarkerPrefix, StringComparison.Ordinal) == true)
                {
                    _markers.Add(method);
                    Monitor.PulseAll(_jitted);
                }
            }
        }

        /// <summary>その名前の区切りの JIT のイベントが届くまで待つ（届いたか）</summary>
        public bool WaitFor(string method, TimeSpan timeout)
        {
            var deadline = DateTime.UtcNow + timeout;

            lock (_jitted)
            {
                while (!_markers.Contains(method))
                {
                    var left = deadline - DateTime.UtcNow;

                    if (left <= TimeSpan.Zero)
                    {
                        return false;
                    }

                    Monitor.Wait(_jitted, left);
                }

                return true;
            }
        }

        /// <summary>届いたイベントの写し（届いた順）</summary>
        public IReadOnlyList<(string Type, string Method)> Snapshot()
        {
            lock (_jitted)
            {
                return [.. _jitted];
            }
        }
    }
}
