using System.Globalization;
using System.Text;

namespace QuickER.CodeGen.CSharp;

/// <summary>
/// OpenAPI の説明書の変換（<see cref="CodeGenerationOptions.GenerateOpenApi"/>）の表を組み立てる partial
/// </summary>
/// <remarks>
/// <para>
/// 変換の本体（説明書の木をたどって直す処理）はテンプレート <c>_11_OpenApi.scriban</c> の固定のコードで、ここは図から決まる
/// 表だけを作る：通信を渡る生成の型・値オブジェクトの中身の型と制約・エンティティの列とカスケードの子・ルート名・
/// 結果が null になりうる操作。
/// </para>
/// <para>
/// 値オブジェクトの制約は生成器が知る規則だけ（文字列の最大長・decimal の精度とスケールから決まる範囲）。
/// 利用者が <c>OnValidate</c> に書いた規則は説明書に載せない。
/// </para>
/// </remarks>
internal sealed partial class CSharpGenerationModelBuilder
{
    /// <summary>出来上がったモデルから OpenAPI の変換の表を組み立てる</summary>
    private CSharpOpenApiModel BuildOpenApiModel(
        CSharpGenerationModel model,
        CodeGenerationOptions options
    )
    {
        string NameOf(string typeName, GenerationBucket declaredIn) =>
            _importedTypeNames.Of(typeName, declaredIn, GenerationBucket.OpenApi);

        var wireTypes = model
            .EntityClasses.Select(entity => (entity.ClassName, DeclaredIn: GenerationBucket.Entity))
            .Concat(
                model.ValueObjectClasses.Select(vo =>
                    (vo.ClassName, DeclaredIn: GenerationBucket.ValueObject)
                )
            )
            .Concat(
                _queryDtoNames.Keys.Select(name =>
                    (ClassName: name, DeclaredIn: GenerationBucket.Repository)
                )
            )
            .DistinctBy(type => type.ClassName, StringComparer.Ordinal)
            .OrderBy(type => type.ClassName, StringComparer.Ordinal)
            .Select(type => $"        typeof({NameOf(type.ClassName, type.DeclaredIn)}),");

        var valueObjects = model.ValueObjectClasses.Select(vo =>
            $"        [typeof({NameOf(vo.ClassName, GenerationBucket.ValueObject)})] = new(typeof({vo.ValueTypeName}), {Literal(vo.MaxLength)}, {DecimalBound(vo, negative: true)}, {DecimalBound(vo, negative: false)}),"
        );

        var entities = model.EntityClasses.Select(entity =>
        {
            // 除外した無制限バイナリ列は JSON では値を運ばない（列の値の表に入れず、エンティティの説明では null を許す）
            var excluded = entity
                .Properties.Where(property =>
                    options.ExcludeUnboundedBinaryColumns && property.IsUnboundedBinary
                )
                .Select(property => $"\"{property.PropertyName}\"")
                .ToList();
            var columns = entity
                .Properties.Where(property =>
                    !(options.ExcludeUnboundedBinaryColumns && property.IsUnboundedBinary)
                )
                .Select(property => $"\"{property.PropertyName}\"");
            var children = entity
                .Navigations.Where(navigation => navigation.Cascade)
                .Select(navigation =>
                    $"(\"{navigation.PropertyName}\", \"{navigation.TypeName}\")"
                );

            return $"        [\"{entity.ClassName}\"] = new([{string.Join(", ", columns)}], [{string.Join(", ", children)}], [{string.Join(", ", excluded)}]),";
        });

        var routes = model.RepositoryClasses.Select(repository =>
            $"        [\"{repository.RemoteRouteName}\"] = \"{repository.EntityClassName}\","
        );

        var nullableResults = model
            .RepositoryClasses.Select(repository => $"{repository.RemoteRouteName}_GetById")
            .Concat(_nullableResultQueryOperations)
            .Select(operation => $"        \"{operation}\",");

        // Include のある名前付きクエリの行が運ぶ親参照（説明書の変換が行のコンポーネントへ足す）
        var includedParents = _includedParentQueryOperations.Select(item =>
            $"        [\"{item.Operation}\"] = [{string.Join(", ", item.Parents.Select(parent => $"(\"{parent.Navigation}\", \"{parent.Parent}\")"))}],"
        );

        return new CSharpOpenApiModel(
            Lines(wireTypes),
            Lines(valueObjects),
            Lines(entities),
            Lines(routes),
            Lines(nullableResults),
            Lines(includedParents)
        );
    }

    /// <summary>行を改行でつなぐ（テンプレートが前後の改行を持つ）</summary>
    private static string Lines(IEnumerable<string> lines) => string.Join("\n", lines);

    /// <summary>null 許容の整数を C# のリテラルにする（null は <c>null</c>）</summary>
    private static string Literal(int? value) =>
        value is { } number ? number.ToString(CultureInfo.InvariantCulture) : "null";

    /// <summary>
    /// decimal の値オブジェクトの精度とスケールから決まる範囲の端（例：精度 10・スケール 2 なら <c>"99999999.99"</c>）を
    /// C# の文字列リテラルにする（範囲を持たない値オブジェクトは <c>null</c>）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 値オブジェクトの検証（<c>ValueObjectDecimalRules</c>）は整数部の桁を精度−スケールまで、小数部の桁をスケールまで許すので、
    /// 端は整数部・小数部とも 9 を並べた値になる。説明書の <c>minimum</c> / <c>maximum</c> は文字列で持つ（Microsoft.OpenApi の型）。
    /// </para>
    /// <para>
    /// スケールが精度より大きい列（PostgreSQL・Oracle の <c>numeric(2,4)</c>）は、小数点の後ろの（スケール−精度）桁が 0 で、残りの桁だけに
    /// 9 が並ぶ（±0.0099）。decimal の小数部は <see cref="MaxDecimalPlaces"/> 桁までなので、この形の端はそこまでの桁で書き、値のある桁が
    /// 残らなければ 0 になる。
    /// </para>
    /// </remarks>
    private static string DecimalBound(CSharpValueObjectModel valueObject, bool negative)
    {
        var precision = valueObject.Precision ?? 0;
        var scale = valueObject.Scale ?? 0;

        if (
            valueObject.ValueTypeName != "decimal"
            || valueObject.Precision is null
            || valueObject.Scale is null
            || precision <= 0
        )
        {
            return "null";
        }

        var integral = Math.Max(precision - scale, 0);
        var leadingZeros = Math.Max(scale - precision, 0);
        // 値のある桁が小数点の直後から始まる列は、宣言の桁をそのまま並べる
        var nines = leadingZeros == 0 ? scale : Math.Min(scale, MaxDecimalPlaces) - leadingZeros;

        if (leadingZeros > 0 && nines <= 0)
        {
            return "\"0\"";
        }

        var text = new StringBuilder()
            .Append(negative ? "-" : string.Empty)
            .Append(integral > 0 ? new string('9', integral) : "0")
            .Append(
                scale > 0
                    ? "." + new string('0', leadingZeros) + new string('9', nines)
                    : string.Empty
            )
            .ToString();

        return $"\"{text}\"";
    }

    /// <summary><see cref="decimal"/> が持てる小数部の桁の上限</summary>
    private const int MaxDecimalPlaces = 28;
}
