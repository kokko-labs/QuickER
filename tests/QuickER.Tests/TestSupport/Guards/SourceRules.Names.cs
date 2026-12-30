using System.IO;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using QuickER.Dialects;

namespace QuickER.Tests.TestSupport.Guards;

/// <summary>ソースの規則の表：名前・方言の宣言（QuickER.Model・QuickER.Dialects の正本を外で写さない）</summary>
internal static partial class SourceRules
{
    /// <summary>生成物の除外の理由</summary>
    private const string GeneratedSourceReason =
        "生成物（*.g.cs のランタイムのパッケージ用ソース・*.Designer.cs のリソースのアクセサ）は手で書くソースではない";

    /// <summary>C# 生成の Repository 方言で分岐している（後の区切りで空にする）</summary>
    private const string DialectCodeGenBranch =
        "C# 生成の Repository 方言で分岐している（生成の方言の宣言へ置き換える区切りで消す）";

    /// <summary>DB 接続ダイアログが方言名で分岐している（後の区切りで空にする）</summary>
    private const string DialectConnectionDialogBranch =
        "DB 接続ダイアログが方言名で表示を出し分けている（接続の設定項目の宣言へ置き換える区切りで消す）";

    /// <summary>既定の方言</summary>
    private const string DialectDefault =
        "既定の方言（図・設定に方言が無いとき・解決できないときの SQL Server）";

    /// <summary>C# 生成の既定・対応一覧と分岐が同じファイルにある</summary>
    private const string DialectCodeGenDefaultAndBranch =
        "C# 生成の Repository 方言の既定・対応一覧と分岐（分岐は生成の方言の宣言へ置き換える区切りで消す）";

    /// <summary>利用者に見せる表示名</summary>
    private const string DialectShownName = "利用者に見せる方言の表示名";

    /// <summary>生成物の名前空間の接尾辞</summary>
    private const string DialectNamespaceSuffix =
        "生成物の方言別の名前空間の接尾辞（パッケージ名の接尾辞と同じ綴り）";

    /// <summary>永続化した値・設定の許可値</summary>
    private const string DialectPersistedValue =
        "図ファイル・設定ファイルに保存する方言の値（名前付きクエリの生 SQL のキー・quicker.json の許可値と例）";

    /// <summary>ランタイムパッケージ用ソースの描画</summary>
    private const string DialectRuntimePackageRendering =
        "ランタイムパッケージ用ソースは方言を固定して描画する（パッケージ 1 本＝方言 1 つ）";

    /// <summary>生成ランタイム</summary>
    private const string DialectGeneratedRuntime =
        "依存ゼロの生成ランタイムは QuickER.Dialects を参照できない（EF Core のプロバイダ名の部分を見て、LIKE のエスケープと、SQLite で値オブジェクトの .Value の列を CAST せずに読み直すかを決める）";

    /// <summary>名前の照合の例外 3：生成する C# の識別子</summary>
    private const string SchemaNameCSharpIdentifier =
        "例外 3: 生成する C# の識別子（言語が区別する綴りで衝突を判定する）";

    /// <summary>制約名の置換規則の写し（<c>.Replace(".", "_").Replace(" ", "_")</c> の連鎖）</summary>
    private static readonly Regex ConstraintNameRuleCopy = new(
        @"\.Replace\(\s*""\.""\s*,\s*""_""\s*\)\s*\.Replace\(\s*"" ""\s*,\s*""_""\s*\)",
        RegexOptions.Compiled
    );

    /// <summary>既定名の組み立て（<c>$"FK_{</c>・<c>$"PK_{</c>・<c>"FK_" +</c>・<c>"PK_" +</c>）</summary>
    private static readonly Regex ConstraintNameComposition = new(
        @"\$""(FK|PK)_\{|""(FK|PK)_""\s*\+",
        RegexOptions.Compiled
    );

    /// <summary>名前の照合の比較の指定（修飾を除いた右端の 2 つの名前）</summary>
    private static readonly Regex SchemaNameComparisonOption = new(
        @"^(StringComparison|StringComparer)\.(Ordinal|OrdinalIgnoreCase|InvariantCulture|InvariantCultureIgnoreCase|CurrentCulture|CurrentCultureIgnoreCase)$",
        RegexOptions.Compiled
    );

    /// <summary>名前の照合の大小・空白の変換</summary>
    private static readonly HashSet<string> SchemaNameConversions = new(StringComparer.Ordinal)
    {
        "Trim",
        "TrimStart",
        "TrimEnd",
        "ToLower",
        "ToLowerInvariant",
        "ToUpper",
        "ToUpperInvariant",
    };

    /// <summary>モデルの名前に触れる文の目印（トークンを空白なしで連結した文に掛ける）</summary>
    private static readonly Regex SchemaNameModelName = new(
        @"\.(TableName|ConstraintName|ResultTypeName|Name)\b|\b(tableName|columnName|queryName|constraintName|fieldName|parameterName)\b|<string,(Entity|Column|QueryDefinition|QueryParameter|ProjectionField|Relationship|UniqueConstraint|EntityViewModel|ColumnViewModel)>",
        RegexOptions.Compiled
    );

    /// <summary>名前の照合の文の先頭（既知の一覧のキーに使う長さ）</summary>
    private const int SchemaNameNeedleLength = 90;

    private static IEnumerable<SourceRule> Names() =>
        [
            // 制約名の置換規則（ConstraintNames.SafeName）の写しを、正本の外に書かない。写しは変更のたびにずれ、同期の計画だけが
            // 前後の空白を除くようになって DDL との名前が食い違った。本文の文字列を全文の正規表現で見る（コメント・文字列の中も数える）
            SourceRule.Forbid(
                "constraint-name-safe-rule-copies",
                "制約名の置換規則は ConstraintNames.SafeName を呼び、写さない",
                ExceptGenerated(Src)
                    .Except(
                        "QuickER.Model/ConstraintNames.cs",
                        "制約名の規則の正本（ConstraintNames）そのもの"
                    ),
                GuardFinder.File(
                    GuardReader.Text,
                    file =>
                        ConstraintNameRuleCopy.Match(file.Text) is { Success: true } match
                            ?
                            [
                                new GuardFinding(
                                    "Replace(\".\", \"_\").Replace(\" \", \"_\")",
                                    file.LineAt(match.Index)
                                ),
                            ]
                            : []
                )
            ),
            // 外部キー・主キーの既定名の組み立てを ConstraintNames の外に書かない（1 行ずつ正規表現で見る。1 行に 1 件）。
            // string.Concat や書式指定などの別の形はすり抜けるので、既定名は必ず ConstraintNames のメソッドで組み立てる
            SourceRule.Forbid(
                "constraint-name-default-compositions",
                "外部キー・主キーの既定名は ConstraintNames.ForeignKey / PrimaryKey で組み立てる",
                ExceptGenerated(Src)
                    .Except(
                        "QuickER.Model/ConstraintNames.cs",
                        "制約名の規則の正本（ConstraintNames）そのもの"
                    ),
                GuardFinder.File(GuardReader.Text, FindConstraintNameCompositions),
                new GuardKnown(
                    "src/QuickER.Provider.Sqlite/SqliteSchemaImporter.cs",
                    "$\"FK_{",
                    1,
                    "名前を持たない SQLite の外部キーへ取込時に付ける識別用の名前（$\"FK_{テーブル}_{参照先}_{id}\"。id を含み、既定名の規則とは別物）"
                )
            ),
            // 一意制約の合成名（UniqueConstraint.SynthesizeName）を直接呼ぶのは、図全体の名前の解決（ConstraintNames.SynthesizeFreeName）の
            // 1 か所だけ。呼び出し側が直接合成すると、どれかの出力だけが番号を足さない名前を出し、ぶつかる図で DDL が断られる。
            // 呼び出しの形（修飾・using static）に依らず、呼ばれる名前が SynthesizeName の呼び出しを、含むメンバーの名前で数える
            SourceRule.Forbid(
                "unique-constraint-synthesize-name-calls",
                "一意制約の名前は ConstraintNames.ResolveUniqueConstraintNames / ResolveUniqueConstraintName を通す",
                ExceptGenerated(Src),
                GuardFinder.Nodes(DescribeSynthesizeNameCall),
                new GuardKnown(
                    "src/QuickER.Model/ConstraintNames.cs",
                    "SynthesizeFreeName",
                    1,
                    "図全体の名前の解決そのもの（ぶつかる名前に番号を足す）"
                )
            ),
            // 生成の参照チェックが数える外部キーの集合は ReferenceCheckForeignKeys の 1 か所で決め、C# 生成器のほかの所で
            // 外部キーの判定（ConstraintNames.DefinesForeignKey）を呼んで集合を組み直さない。組み直すと、記述子・警告・
            // API リファレンスのどれかだけが違う外部キーを数える。呼び出しの形に依らず、含むメンバーの名前で数える
            SourceRule.Forbid(
                "reference-check-foreign-key-set-calls",
                "C# 生成器が数える外部キーは ReferenceCheckForeignKeys.Resolve を通し、DefinesForeignKey を直接呼ばない",
                SourceScope.Under("src/QuickER.CodeGen.CSharp"),
                GuardFinder.Nodes(DescribeDefinesForeignKeyCall),
                new GuardKnown(
                    "src/QuickER.CodeGen.CSharp/ReferenceCheckForeignKeys.cs",
                    "Resolve",
                    1,
                    "参照チェックが数える外部キーの集合の正本そのもの"
                )
            ),
            // 図の ViewModel の名前を検査なしで当てる関数（ApplyTableName・ApplyName・ApplyConstraintName）を呼ぶのは、検査を済ませた
            // 設定口・履歴の往復・先に全部の名前を検査した一括の改名とツールだけ。ほかの入口が呼ぶと、使えない名前が図に入る。
            // 呼び出しの形に依らず、含むメンバーの名前で数える
            SourceRule.Forbid(
                "view-model-name-apply-calls",
                "図の名前は検査を通す設定口（TableName・Name・ConstraintName）へ代入し、検査なしの Apply* を呼ばない",
                ExceptGenerated(SourceScope.Under("src")),
                GuardFinder.Nodes(DescribeNameApplyCall),
                new GuardKnown(
                    "src/QuickER.Gui/ViewModels/EntityViewModel.cs",
                    "TableName",
                    1,
                    "検査を済ませた設定口そのもの"
                ),
                new GuardKnown(
                    "src/QuickER.Gui/ViewModels/ColumnViewModel.cs",
                    "Name",
                    1,
                    "検査を済ませた設定口そのもの"
                ),
                new GuardKnown(
                    "src/QuickER.Gui/ViewModels/UniqueConstraintViewModel.cs",
                    "Name",
                    1,
                    "検査を済ませた設定口そのもの"
                ),
                new GuardKnown(
                    "src/QuickER.Gui/ViewModels/RelationshipViewModel.cs",
                    "ConstraintName",
                    1,
                    "検査を済ませた設定口そのもの"
                ),
                new GuardKnown(
                    "src/QuickER.Gui/UndoRedo/DiagramChangeTracker.cs",
                    "",
                    4,
                    "元に戻す・やり直すの適用（履歴の往復は検査の対象外）"
                ),
                new GuardKnown(
                    "src/QuickER.Gui/UndoRedo/RenameElementsCommand.cs",
                    "Apply",
                    2,
                    "一括の改名。一覧が選んだ名前の全部を先に検査している"
                ),
                new GuardKnown(
                    "src/QuickER.Gui/ViewModels/MainViewModel.cs",
                    "ApplyUniqueConstraintRedefinition",
                    1,
                    "内蔵チャットのツールの定義し直し。ツールが当てる前に検査している"
                )
            ),
            // 意味モデル（QuickER.Model）は方言名から識別子の上限を引かない（上限は呼び出し側が引数で渡す）。
            // 構文木で IdentifierLengthLimits という名前の参照を数える（コメント・XmlDoc の中の言及は数えない）
            SourceRule.Forbid(
                "model-dialect-lookups",
                "Model は方言名から識別子の上限を引かず、上限は呼び出し側が引数で渡す",
                SourceScope.Under("src/QuickER.Model"),
                GuardFinder.Nodes(node =>
                    node is IdentifierNameSyntax { Identifier.ValueText: "IdentifierLengthLimits" }
                        ? "IdentifierLengthLimits"
                        : null
                )
            ),
            // 図の名前の同一性の判定を SchemaNames の外で素の比較で書かない。比較の指定（StringComparison / StringComparer の Ordinal・
            // IgnoreCase 系）か大小・空白の変換（Trim・ToLower*・ToUpper*）を含む文のうち、モデルの名前に触れるものを拾う。
            // 拾う単位は文（if / while などの見出しの式の中ならその式だけ・文の外ならメンバー）で、何かは文のトークンを空白なしで
            // 連結した先頭 90 字。例外は理由つき（DB 取込のカタログの照合・生成した C# の識別子・綴りの判定・モデルの名前でないもの）
            SourceRule.Forbid(
                "schema-name-comparisons",
                "図の名前の照合は SchemaNames（AreSame / Comparer / ToStoredForm / Key）を使い、モデルの名前でない・例外なら理由つきで一覧に載せる",
                ExceptGenerated(Src)
                    .Except(
                        "QuickER.Model/SchemaNames.cs",
                        "名前の同一性の正本（SchemaNames）そのもの"
                    ),
                GuardFinder.File(GuardReader.SyntaxNodes, FindSchemaNameComparisons),
                new(
                    "src/QuickER.Model/DatabaseObjects.cs",
                    "publicboolEquals(DatabaseObject?other)=>otherisnotnull&&Kind==other.Kind&&string.Equals(Na",
                    1,
                    "図の名前の照合ではない（DB から読んだ物の綴りが前の一覧と同じかを見る。綴りだけの変更も未保存にする）"
                ),
                new(
                    "src/QuickER.Provider/DatabaseObjectCollector.cs",
                    "publicIReadOnlyList<SchemaTableObjects>Build()=>[..tables.Values.Where(entry=>_byTable.Con",
                    1,
                    "同一性の判定ではない（DB の物の名前を序数の順に並べて、一覧の並びをカタログの返す順に依らなくする）"
                ),
                new(
                    "src/QuickER.Provider/DatabaseObjectCollector.cs",
                    "varfound=items.FindLast(item=>item.Kind==kind&&string.Equals(item.Name,name,StringComparis",
                    1,
                    "図の名前の照合ではない（カタログの行を物ごとにまとめる。大文字小文字だけ違う 2 つの物を 1 つに混ぜない）"
                ),
                new(
                    "src/QuickER.Provider/SchemaDiffService.cs",
                    "varrenameColumns=columnPairs.Any(pair=>!string.Equals(pair.Key.Name,pair.Value.Name,String",
                    1,
                    "同一性の判定ではなく、SchemaNames が同じとみなして組んだ相手と綴りまで一致するかを見る判定（違えば DB の綴りへ揃える）。同一性は SchemaNames が決める"
                ),
                new(
                    "src/QuickER.Provider/Sync/Restore/SchemaConstraint.cs",
                    "internalboolHasSameName(SchemaConstraintother)=>string.Equals(Name,other.Name,StringCompar",
                    1,
                    "図の名前の照合ではない（どちらも DB から読んだ制約名。大文字小文字だけ違う同じ定義の 2 本のうち、消えた方を答えるために綴りのまま比べる）"
                ),
                new(
                    "src/QuickER.Provider/Sync/Selection/SelectionRules.ItemsWithCollidingConstraintNames.cs",
                    "SyncPlanWarningNameCollisionWarning(intcandidate,List<int>partners)=>new(SyncPlanWarningKi",
                    1,
                    "照合ではない（重なると決まった制約名を、名指しの文で綴りごとにまとめる）"
                ),
                new(
                    "src/QuickER.Provider/Sync/Selection/SelectionRules.ItemsWithCollidingConstraintNames.cs",
                    "return[..candidates.OrderBy(c=>c.Stage).ThenBy(c=>SchemaNames.Key(c.Table),StringComparer.",
                    1,
                    "同一性の判定ではない（残す側の順を決めるため、SchemaNames.Key で畳んだ表と制約の名前を序数の順に並べる）"
                ),
                new(
                    "src/QuickER.Provider/Sync/Selection/SelectionRules.ItemsWithCollidingConstraintNames.cs",
                    "privatestaticDictionary<(int,int),IReadOnlyList<string>>CollisionsOf(List<ConstraintNameCa",
                    1,
                    "同一性の判定ではない（比べる組を SchemaNames.Key で絞るだけ。重なるかは ConstraintNamesCollide が決める）。残る素の比較は、名指しに出す綴りの重複を除くもの"
                ),
                new(
                    "src/QuickER.Provider/Sync/Selection/ForeignKeyReplacements.cs",
                    "created.OrderBy(s=>s.Name,StringComparer.Ordinal)",
                    1,
                    "同一性の判定ではない（作る側の外部キーを名前の序数の順に並べて、組の決まりを項目の並びに依らなくする）"
                ),
                new(
                    "src/QuickER.Provider/Sync/Selection/ForeignKeyReplacements.cs",
                    "varremoving=removed.Where(s=>s.Definition==creating.Definition&&(!sameActions||s.Actions==",
                    1,
                    "同一性の判定ではない（定義は SchemaNames.Key で畳んだ鍵で比べる）。残る素の比較は、同じ定義の外部キーを名前の序数の順に並べるもの"
                ),
                new(
                    "src/QuickER.Provider/Sync/Selection/SelectionRules.RemovalsLosingPromisedKeys.cs",
                    "varkept=state.Items.Select(item=>RemovedKeyOf(item,context)).OfType<RemovedKey>().Where(r=",
                    1,
                    "同一性の判定ではない（列の集合は KeyColumnsId で畳んだ鍵で比べる）。残る素の比較は、同じ集合を外す項目を、一意制約・主キーの順と名前の序数の順に並べるもの"
                ),
                new(
                    "src/QuickER.Model/ForeignKeyColumnResolver.cs",
                    "varranks=new(Func<CandidateColumn,bool>Matches,boolAllowPrimaryKey)[]{(column=>expectedNam",
                    1,
                    "外部キーの列の推論の優先ランク。同名の判定は SchemaNames.AreSame へ移した。残る素の比較は接尾辞の一致（EndsWith）で同一性の判定ではない"
                ),
                new(
                    "src/QuickER.CodeGen.UI/QueryItemViewModel.cs",
                    "returnnewQueryDefinition{Id=Id,EntityId=EntityId,Name=Name,Description=Description,Returns",
                    1,
                    "クエリ定義の組み立て。名前の前後の空白はモデルの setter が除く。残る Trim は型トークン・戻り型の値（名前ではない）"
                ),
                new(
                    "src/QuickER.AI.Mock/MockDesignDocExporter.cs",
                    "varlabels=members.Select(m=>ResolveName(m.Attrs,m.Tag,forLabels,wrappingLabels).Name).Wher",
                    1,
                    "モデルの名前ではない（モック画面の項目のラベル）"
                ),
                new(
                    "src/QuickER.AI.Mock/MockDesignDocExporter.cs",
                    "privatestaticstringScreenDisplayName(MockScreenscreen)=>string.IsNullOrWhiteSpace(screen.N",
                    1,
                    "モデルの名前ではない（モック画面の名前）"
                ),
                new(
                    "src/QuickER.AI.Mock/MockResumePrompt.cs",
                    "varname=string.IsNullOrWhiteSpace(screen.Name)?screen.File:screen.Name.Trim();",
                    1,
                    "モデルの名前ではない（モック画面の名前）"
                ),
                new(
                    "src/QuickER.AI.Mock/MockScriptNames.cs",
                    "publicstaticIReadOnlyList<MockScriptNameCollision>FindCollisions(IEnumerable<(stringFile,s",
                    1,
                    "モデルの名前ではない（画面のスクリプトが宣言する名前。JavaScript は大文字小文字を区別する）"
                ),
                new(
                    "src/QuickER.AI.Mock/MockContentValidator.cs",
                    "internalstaticIReadOnlyList<string>DetectScriptNameCollisions(stringfile,IEnumerable<(stri",
                    1,
                    "モデルの名前ではない（比べるのは画面のファイル名。名前はスクリプトの宣言を警告の文へ書くだけ）"
                ),
                new(
                    "src/QuickER.AI.UI/ChatConnectionSettingsViewModel.cs",
                    "ApiModelCandidates.Any(c=>string.Equals(c.Name,m,StringComparison.OrdinalIgnoreCase))",
                    1,
                    "モデルの名前ではない（AI のモデル名）"
                ),
                new(
                    "src/QuickER.AI.UI/ChatConnectionSettingsViewModel.cs",
                    "CopilotModelCandidates.Any(c=>string.Equals(c.Name,m,StringComparison.OrdinalIgnoreCase))",
                    1,
                    "モデルの名前ではない（AI のモデル名）"
                ),
                new(
                    "src/QuickER.Cli/GenerationConfigLoader.cs",
                    "privatestaticreadonlyHashSet<string>KnownConfigKeys=new(GenerationConfigSchema.Keys.Select",
                    1,
                    "モデルの名前ではない（設定ファイルのキー）"
                ),
                new(
                    "src/QuickER.CodeGen.CSharp/CSharpGenerationModelBuilder.Remote.cs",
                    "privatestaticstringPayloadPropertyName(QueryPayloadParameterparameter)=>string.IsNullOrEmp",
                    1,
                    "照合ではない（名前付きクエリのパラメータ名から、要求の本文のプロパティ名＝PascalCase を作る。パラメータ名はモデルの表・列の名前でない）"
                ),
                new(
                    "src/QuickER.CodeGen.CSharp/CSharpGenerationModelBuilder.SampleData.cs",
                    "var(label,separator)=column.IsPrimaryKey?(column.Name.ToUpperInvariant(),\"-00\"):(column.Na",
                    1,
                    "照合ではない（インメモリのサンプル値の組み立て）"
                ),
                new(
                    "src/QuickER.CodeGen.CSharp/GeneratedTypeNames.cs",
                    "varrefused=newHashSet<string>(collisions.SelectMany(collision=>collision.Names).Concat(res",
                    1,
                    "例外 3: 生成する C# の識別子（言語が区別する綴りで衝突を判定する）＝エラーにした型名"
                ),
                new(
                    "src/QuickER.CodeGen.CSharp/GeneratedTypeNames.cs",
                    "varcaseVariants=remaining.GroupBy(use=>use.Name,StringComparer.OrdinalIgnoreCase).Where(gr",
                    1,
                    "例外 3: 生成する C# の識別子＝大文字小文字だけ違う型名の組（警告。綴りは言語が区別するので止めない）"
                ),
                new(
                    "src/QuickER.CodeGen.CSharp/GeneratedMemberNames.cs",
                    "publicstaticIReadOnlyList<(IReadOnlyList<string>Spellings,IReadOnlyList<TOrigin>Origins)>F",
                    1,
                    "例外 3: 生成する C# の識別子＝JSON の規則（大小無視）でまとめたメンバー名の綴りを数える（綴りが 2 つ以上ならエラー）"
                ),
                new(
                    "src/QuickER.CodeGen.CSharp/GeneratedMemberNames.cs",
                    "publicstaticIReadOnlyList<(stringName,IReadOnlyList<TOrigin>Origins)>FindDuplicates<TOrigi",
                    1,
                    "例外 3: 生成する C# の識別子＝1 つのクラスのメンバー名の重なり（宣言は、言語が区別する綴りでぶつかる）"
                ),
                new(
                    "src/QuickER.CodeGen.CSharp/GeneratedNameConflicts.cs",
                    "publicboolIsSameAs(GeneratedNameConflictother)=>Kind==other.Kind&&ScopeId==other.ScopeId&&",
                    1,
                    "例外 3: 生成する C# の識別子＝変えた名前を除く前と後の図で、同じぶつかりかを比べる（ぶつかった識別子の綴り）"
                ),
                new(
                    "src/QuickER.CodeGen.CSharp/NameInputRules.cs",
                    "boolIsSameColumnName(GeneratedNameOriginorigin)=>isColumn&&origin.Kind==GeneratedNameOrigi",
                    1,
                    "例外 3: 生成する C# の識別子＝同じ綴りの列は表をまたいで 1 つの値オブジェクトの型を共有するので、綴りまで一致する列を相手から外す"
                ),
                new(
                    "src/QuickER.CodeGen.CSharp/CSharpGenerationModelBuilder.NavigationNames.cs",
                    "vartaken=newHashSet<string>(GeneratedFixedMemberNames.EntityAndEditModelMembers,StringComp",
                    1,
                    "例外 3: 生成する C# の識別子＝自己参照の親参照が避けるメンバー名の集合（エンティティを読み書きする JSON の規則と同じ大小無視）"
                ),
                new(
                    "src/QuickER.CodeGen.CSharp/CSharpGenerationModelBuilder.EfCore.cs",
                    "varowners=mappedEntities.GroupBy(entity=>_nameConverter.ToDbSetName(entity.TableName),Stri",
                    1,
                    "例外 3: 生成する C# の識別子＝DbSet の名前の重なり（同じクラスの中の宣言は、言語が区別する綴りでぶつかる）"
                ),
                new(
                    "src/QuickER.CodeGen.CSharp/CSharpGenerationModelBuilder.Sync.cs",
                    "vartypeNames=newExpressionTypeNames(options,newHashSet<string>([..targets.Select(entity=>T",
                    1,
                    "例外 3: 生成する C# の識別子＝同期の記述子の一覧が宣言するメンバー名の集合（式に書く型を隠すかは、言語が区別する綴りで決まる）"
                ),
                new(
                    "src/QuickER.CodeGen.CSharp/CSharpGenerationModelBuilder.cs",
                    "privateExpressionTypeNamesEditModelTypeNames(Entityentity,IReadOnlyList<CSharpNavigationMo",
                    1,
                    "例外 3: 生成する C# の識別子＝EditModel が宣言するメンバー名の集合（式に書く型を隠すかは、言語が区別する綴りで決まる）"
                ),
                new(
                    "src/QuickER.CodeGen.CSharp/CSharpGenerationModelBuilder.cs",
                    "privateExpressionTypeNamesEntityTypeNames(Entityentity,IReadOnlyList<NavigationInfo>naviga",
                    1,
                    "例外 3: 生成する C# の識別子＝エンティティが宣言するメンバー名の集合（式に書く型を隠すかは、言語が区別する綴りで決まる）"
                ),
                new(
                    "src/QuickER.CodeGen.CSharp/CSharpGenerationModelBuilder.ValueObjects.cs",
                    "!string.Equals(key,_nameConverter.ToColumnKey(column.Name),StringComparison.Ordinal)",
                    1,
                    SchemaNameCSharpIdentifier + "＝値オブジェクトの列キー"
                ),
                new(
                    "src/QuickER.CodeGen.CSharp/CSharpGenerationModelBuilder.ValueObjects.cs",
                    "vardistinctTypes=resolved.Select(id=>_nameConverter.ToValueObjectClassName(owners[id].Colu",
                    1,
                    SchemaNameCSharpIdentifier + "＝値オブジェクトのクラス名"
                ),
                new(
                    "src/QuickER.CodeGen.CSharp/CSharpGenerationModelBuilder.ValueObjects.cs",
                    "varnatives=members.Where(member=>string.Equals(_nameConverter.ToColumnKey(member.Column.Na",
                    1,
                    SchemaNameCSharpIdentifier + "＝値オブジェクトの列キー"
                ),
                new(
                    "src/QuickER.CodeGen.UI/OutputFolderNamespaceSuggester.cs",
                    "csproj=current.EnumerateFiles(\"*.csproj\",SearchOption.TopDirectoryOnly).OrderBy(file=>file",
                    1,
                    "モデルの名前ではない（ファイル名の並び）"
                ),
                new(
                    "src/QuickER.CodeReverse.CSharp/CSharpReverseParser.cs",
                    "varcolumnsByPropertyName=newDictionary<string,Column>(StringComparer.Ordinal);",
                    1,
                    SchemaNameCSharpIdentifier + "＝プロパティ名から列を引く"
                ),
                new(
                    "src/QuickER.CodeReverse.CSharp/CSharpReverseParser.cs",
                    "varargument=FindAttribute(classDecl.AttributeLists,\"DbTableMeta\")?.ArgumentList?.Arguments",
                    1,
                    "モデルの名前ではない（C# の属性の引数名）"
                ),
                new(
                    "src/QuickER.CodeReverse.CSharp/CSharpReverseParser.cs",
                    "privatestaticAttributeArgumentSyntax?FindNamedArgument(AttributeSyntaxattribute,stringargu",
                    1,
                    "モデルの名前ではない（C# の属性の引数名）"
                ),
                new(
                    "src/QuickER.Db.UI/DbConnectionDialogViewModel.cs",
                    "Mode==DbConnectionDialogMode.Sync&&!string.Equals(lastUsed.Value.Profile.Dbms,SelectedProv",
                    1,
                    "モデルの名前ではない（方言名）"
                ),
                new(
                    "src/QuickER.Db.UI/DbConnectionDialogViewModel.cs",
                    "privateboolIsSameDbms(stringdbms)=>string.Equals(dbms,SelectedProvider.Name,StringComparis",
                    1,
                    "モデルの名前ではない（方言名）"
                ),
                new(
                    "src/QuickER.Db.UI/DbConnectionDialogViewModel.cs",
                    "privateboolCanRenameProfile()=>SelectedProfileis{}profile&&!string.IsNullOrWhiteSpace(Prof",
                    1,
                    "モデルの名前ではない（接続プロファイル名）"
                ),
                new(
                    "src/QuickER.Db.UI/SqlConnectionProfileStore.cs",
                    "varprofiles=data.Profiles.OrderBy(p=>p.Name,StringComparer.OrdinalIgnoreCase).ToList();",
                    1,
                    "モデルの名前ではない（接続プロファイル名の並び）"
                ),
                new(
                    "src/QuickER.AI.Chat/ErDiagramHostChatAdapter.cs",
                    "privatestaticreadonlyDictionary<string,object>CatalogSchemas=ErDiagramToolCatalog.GetDefin",
                    1,
                    "モデルの名前ではない（ツール名 → 入力スキーマ）"
                ),
                new(
                    "src/QuickER.Mcp/McpToolSet.cs",
                    "_schemas=tools.ToDictionary(tool=>tool.Name,tool=>tool.InputSchema,StringComparer.Ordinal)",
                    1,
                    "モデルの名前ではない（ツール名 → 入力スキーマ）"
                ),
                new(
                    "src/QuickER.Provider/DatabaseProviderRegistry.cs",
                    "_byName=providers.ToDictionary(p=>p.Name,StringComparer.OrdinalIgnoreCase);",
                    1,
                    "モデルの名前ではない（方言名）"
                ),
                new(
                    "src/QuickER.Provider/SchemaSignature.cs",
                    "returnstring.Join(\",\",entity.UniqueConstraints.Select(u=>(u.Name??\"\")+\"(\"+string.Join(\"+\",",
                    1,
                    "変更の検知（綴りの違いも変更として数える署名）"
                ),
                new(
                    "src/QuickER.Provider/SchemaSignature.cs",
                    "vare=string.Join(\"|\",entities.OrderBy(x=>x.TableName,StringComparer.Ordinal).Select(x=>x.T",
                    1,
                    "変更の検知（綴りの違いも変更として数える署名）＝テーブルの並びを序数の全順序で決める"
                ),
                new(
                    "src/QuickER.Provider/SchemaSignature.cs",
                    "varr=string.Join(\"|\",relationships.Select(x=>x.SourceEntityId+\">\"+x.TargetEntityId+\":\"+x.T",
                    1,
                    "変更の検知（綴りの違いも変更として数える署名）＝リレーションの並びを序数の全順序で決める"
                ),
                new(
                    "src/QuickER.Provider.MySql/MySqlTypeNotation.cs",
                    "varwords=parts.Name.ToLowerInvariant();",
                    2,
                    "モデルの名前ではない（型の表記の型名）"
                ),
                new(
                    "src/QuickER.Provider.Sqlite/SqliteRebuildBlockers.cs",
                    "varunavailable=keys.All.Where(key=>!key.IsConstraint).ToDictionary(key=>key.Name,keys.Unav",
                    1,
                    "モデルの名前ではない（同じ DB のカタログが返す索引の名前を、綴りのまま引く）"
                ),
                new(
                    "src/QuickER.Provider.Sqlite/SqliteRebuildBlockers.cs",
                    "vardefaults=candidates.First().Columns.ToDictionary(column=>column.Name!,column=>SqliteTab",
                    1,
                    "モデルの名前ではない（同じ DB のカタログが返す列の名前を、綴りのまま引く）"
                ),
                new(
                    "src/QuickER.Provider.Sqlite/SqliteRebuildBlockers.cs",
                    "staticboolHasDistinctColumns(SqliteIndexKeykey)=>key.Columns.All(column=>column.Nameisnotn",
                    1,
                    "モデルの名前ではない（同じ DB のカタログが返す、1 つの索引の中の列の名前の重なり）"
                ),
                new(
                    "src/QuickER.Provider.Sqlite/SqliteRebuildBlockers.cs",
                    "staticstringColumnSet(SqliteIndexKeykey)=>string.Join('\\0',key.Columns.Select(column=>colu",
                    1,
                    "モデルの名前ではない（同じ DB のカタログが返す、索引の列の組の鍵）"
                ),
                new(
                    "src/QuickER.Provider.Sqlite/SqliteRebuildBlockers.cs",
                    "vardefaults=SqliteTableColumns.Names(conn,name,commandTimeoutSeconds).ToDictionary(column=",
                    1,
                    "モデルの名前ではない（同じ DB のカタログが返す列の名前を、綴りのまま引く）"
                ),
                new(
                    "src/QuickER.Provider.MySql/MySqlTypeWidening.cs",
                    "varname=parts.Name.ToLowerInvariant();",
                    1,
                    "モデルの名前ではない（型の表記の型名）"
                ),
                new(
                    "src/QuickER.Provider.MySql/MySqlTypeWidening.cs",
                    "privatestaticboolWidensMembers(TypeNotationPartso,TypeNotationPartsn)=>o.Name==n.Name&&n.N",
                    1,
                    "モデルの名前ではない（enum・set の選択肢の文字を、綴りまで同じかで比べる）"
                ),
                new(
                    "src/QuickER.Provider/SqlColumnTypePresence.cs",
                    "varnames=columns.Where(pair=>HasNoType(pair.Column)).Select(pair=>$\"'{pair.TableName}.{pai",
                    1,
                    "照合ではない（型の無い列の名指しを、例外の文で綴りごとに 1 つにまとめる）"
                ),
                new(
                    "src/QuickER.Provider.PostgreSql/PostgreSqlTypeNotation.cs",
                    "varspelledName=TypeNotationParts.Compose(parts.Name,null,parts.Tail).ToLowerInvariant();",
                    1,
                    "モデルの名前ではない（型の表記の型名）"
                ),
                new(
                    "src/QuickER.Provider.Oracle/OracleTypeNotation.cs",
                    "varname=TypeNotationParts.Compose(parts.Name,null,parts.Tail).ToUpperInvariant();",
                    1,
                    "モデルの名前ではない（型の表記の型名）"
                ),
                new(
                    "src/QuickER.Provider/SqlTypeText.cs",
                    "varoffenders=columns.Where(pair=>!IsSafe(pair.Column.DataType,dialect)).Select(pair=>$\"{Sq",
                    1,
                    "照合ではない（エラーメッセージの組み立て）"
                ),
                new(
                    "src/QuickER.CodeGen.CSharp/Queries/QueryDefinitionRules.cs",
                    "varsiblingMethodNames=others.Where(other=>other.EntityId==query.EntityId).Select(other=>To",
                    1,
                    SchemaNameCSharpIdentifier + "＝生成するメソッド名の衝突"
                ),
                new(
                    "src/QuickER.CodeGen.CSharp/Queries/QueryDefinitionRules.cs",
                    "varotherResultTypeNames=others.Where(other=>other.Returns==QueryReturnShape.Projection&&To",
                    1,
                    SchemaNameCSharpIdentifier + "＝射影の DTO の型名の衝突"
                ),
                new(
                    "src/QuickER.CodeGen.CSharp/Queries/QueryDefinitionRules.cs",
                    "returnstring.Equals(fieldName,resultTypeName,StringComparison.Ordinal)?QueryRuleViolation.",
                    1,
                    SchemaNameCSharpIdentifier
                        + "＝射影のフィールド名（プロパティ）と結果の型名（クラス）の衝突"
                ),
                new(
                    "src/QuickER.CodeGen.CSharp/Queries/QueryDefinitionRules.cs",
                    "IsReservedParameterName(parameterName)||string.Equals(parameterName,selectorFieldName,Stri",
                    1,
                    SchemaNameCSharpIdentifier
                        + "＝パラメータ名と射影の選択式の静的フィールド名の衝突"
                ),
                new(
                    "src/QuickER.Gui/Services/DocumentFileWatcher.cs",
                    "string.Equals(e.Name,targetName,StringComparison.OrdinalIgnoreCase)",
                    1,
                    "モデルの名前ではない（ファイル名）"
                ),
                new(
                    "src/QuickER.Gui/Services/MermaidExporter.cs",
                    "returnwritten.Select((relationship,index)=>(relationship,index)).Any(item=>!string.IsNullO",
                    1,
                    "往復の検査（書いた名前が綴りまでそのまま取り込まれるかを見る）"
                ),
                new(
                    "src/QuickER.Gui/Services/TableDefinitionContentBuilder.cs",
                    "publicstaticList<Entity>OrderEntities(IEnumerable<Entity>entities)=>entities.OrderBy(entit",
                    1,
                    "照合ではない（定義書の表示の並び）"
                ),
                new(
                    "src/QuickER.Gui/ViewModels/MainViewModel.DiagramList.cs",
                    "privateIEnumerable<EntityViewModel>CollectTableListItems(stringfilter)=>Entities.Where(ent",
                    1,
                    "照合ではない（左のパネルの一覧の表示の並び）"
                ),
                new(
                    "src/QuickER.Gui/ViewModels/MainViewModel.DiagramList.cs",
                    "varordered=Relationships.OrderBy(relationship=>relationship.Source.TableName,StringCompare",
                    1,
                    "照合ではない（左のパネルの一覧の表示の並び）"
                ),
                new(
                    "src/QuickER.Gui/Services/TableDefinitionDocumentExporter.cs",
                    "varsanitized=newstring(tableName.Where(ch=>!InvalidWorksheetNameChars.Contains(ch)).ToArra",
                    1,
                    "モデルの名前ではない（シート名の組み立て）"
                ),
                new(
                    "src/QuickER.Gui/Services/TableDefinitionDocumentImporter.cs",
                    "vartargetDbms=workbook.CustomProperties.FirstOrDefault(property=>string.Equals(property.Na",
                    1,
                    "モデルの名前ではない（ブックのカスタムプロパティ名）"
                ),
                new(
                    "src/QuickER.Gui/Services/TableDefinitionDocumentImporter.cs",
                    "varraw=workbook.CustomProperties.FirstOrDefault(property=>string.Equals(property.Name,Tabl",
                    1,
                    "モデルの名前ではない（ブックのカスタムプロパティ名）"
                ),
                new(
                    "src/QuickER.Gui/Services/TableDefinitionDocumentImporter.cs",
                    "varcolumn=newColumn{Name=columnName,Description=GetCellText(worksheet,row,3),DataType=data",
                    1,
                    "照合ではない（キー欄の PK / FK の記号）"
                )
            ),
            // 方言名の文字列は方言の宣言（QuickER.Dialects）に置き、機能は方言の宣言に問い合わせる（規則 1・3）。
            // 値が 5 つの方言名のどれかと大文字小文字を無視して完全に一致する文字列リテラルを、綴りどおりの値で数える
            // （部分一致・前後の空白・補間文字列の中は拾わない。コメント・XmlDoc の中は数えない）
            SourceRule.Forbid(
                "dialect-name-literals",
                "方言名の文字列は QuickER.Dialects に置き、機能は方言の宣言に問い合わせる（規則 1・3）",
                Src.Except("QuickER.Dialects/", "方言名の正本（方言の宣言）そのもの"),
                GuardFinder.Nodes(node =>
                    node is LiteralExpressionSyntax literal
                    && literal.IsKind(SyntaxKind.StringLiteralExpression)
                    && DialectNames.All.Any(name =>
                        string.Equals(
                            name,
                            literal.Token.ValueText,
                            StringComparison.OrdinalIgnoreCase
                        )
                    )
                        ? literal.Token.ValueText
                        : null
                ),
                new(
                    "src/QuickER.AI.Mock/MockProjectScaffoldService.cs",
                    "sqlserver",
                    1,
                    DialectDefault
                ),
                new(
                    "src/QuickER.AI.Mock/MockProjectTargetProfile.cs",
                    "sqlite",
                    2,
                    DialectCodeGenBranch
                ),
                new(
                    "src/QuickER.AI.Mock/MockProjectTargetProfile.cs",
                    "sqlserver",
                    2,
                    DialectCodeGenBranch
                ),
                new(
                    "src/QuickER.Cli/GenerationConfigSchema.cs",
                    "sqlite",
                    2,
                    DialectPersistedValue
                ),
                new(
                    "src/QuickER.Cli/GenerationConfigSchema.cs",
                    "sqlserver",
                    1,
                    DialectPersistedValue
                ),
                new(
                    "src/QuickER.CodeGen.CSharp/CSharpCodeGenerationService.cs",
                    "sqlite",
                    1,
                    DialectCodeGenBranch
                ),
                new(
                    "src/QuickER.CodeGen.CSharp/CSharpCodeGenerationService.cs",
                    "sqlserver",
                    1,
                    DialectCodeGenBranch
                ),
                new(
                    "src/QuickER.CodeGen.CSharp/CodeGenerationOptions.cs",
                    "sqlite",
                    1,
                    DialectCodeGenDefaultAndBranch
                ),
                new(
                    "src/QuickER.CodeGen.CSharp/CodeGenerationOptions.cs",
                    "sqlserver",
                    4,
                    DialectCodeGenDefaultAndBranch
                ),
                new(
                    "src/QuickER.CodeGen.CSharp/GeneratedFilePlanner.cs",
                    "SqlServer",
                    1,
                    DialectNamespaceSuffix
                ),
                new(
                    "src/QuickER.CodeGen.CSharp/GeneratedFilePlanner.cs",
                    "Sqlite",
                    1,
                    DialectNamespaceSuffix
                ),
                new(
                    "src/QuickER.CodeGen.CSharp/GeneratedFilePlanner.cs",
                    "sqlite",
                    1,
                    DialectCodeGenBranch
                ),
                new(
                    "src/QuickER.CodeGen.CSharp/GeneratedFileUsings.cs",
                    "sqlite",
                    1,
                    DialectCodeGenBranch
                ),
                new(
                    "src/QuickER.CodeGen.CSharp/MultiDialectTypeReconciler.cs",
                    "sqlserver",
                    1,
                    DialectCodeGenBranch
                ),
                new(
                    "src/QuickER.CodeGen.CSharp/RuntimePackageSourceRenderer.cs",
                    "sqlite",
                    1,
                    DialectRuntimePackageRendering
                ),
                new(
                    "src/QuickER.CodeGen.CSharp/RuntimePackageSourceRenderer.cs",
                    "sqlserver",
                    11,
                    DialectRuntimePackageRendering
                ),
                new(
                    "src/QuickER.CodeGen.CSharp/RuntimePackages.cs",
                    "sqlite",
                    1,
                    DialectCodeGenBranch
                ),
                new(
                    "src/QuickER.CodeGen.CSharp/ScribanCSharpRenderer.cs",
                    "SQLite",
                    1,
                    DialectShownName
                ),
                new(
                    "src/QuickER.CodeGen.CSharp/ScribanCSharpRenderer.cs",
                    "sqlite",
                    2,
                    DialectCodeGenBranch
                ),
                new(
                    "src/QuickER.CodeGen.CSharp/ScribanCSharpRenderer.cs",
                    "sqlserver",
                    2,
                    DialectCodeGenDefaultAndBranch
                ),
                new(
                    "src/QuickER.CodeGen.UI/QueryItemViewModel.cs",
                    "sqlite",
                    3,
                    DialectPersistedValue
                ),
                new(
                    "src/QuickER.CodeGen.UI/QueryItemViewModel.cs",
                    "sqlserver",
                    3,
                    DialectPersistedValue
                ),
                new(
                    "src/QuickER.Db.UI/DbConnectionDialogViewModel.cs",
                    "mysql",
                    1,
                    DialectConnectionDialogBranch
                ),
                new(
                    "src/QuickER.Db.UI/DbConnectionDialogViewModel.cs",
                    "oracle",
                    1,
                    DialectConnectionDialogBranch
                ),
                new(
                    "src/QuickER.Db.UI/DbConnectionDialogViewModel.cs",
                    "postgresql",
                    1,
                    DialectConnectionDialogBranch
                ),
                new(
                    "src/QuickER.Db.UI/DbConnectionDialogViewModel.cs",
                    "sqlserver",
                    1,
                    DialectDefault
                ),
                new(
                    "src/QuickER.Db.UI/IDbConnectionDialogPresenter.cs",
                    "sqlserver",
                    1,
                    DialectDefault
                ),
                new("src/QuickER.Gui/ViewModels/MainViewModel.cs", "sqlserver", 1, DialectDefault),
                new("src/QuickER.Provider.MySql/MySqlProvider.cs", "MySQL", 1, DialectShownName),
                new("src/QuickER.Provider.Oracle/OracleProvider.cs", "Oracle", 1, DialectShownName),
                new(
                    "src/QuickER.Provider.PostgreSql/PostgreSqlProvider.cs",
                    "PostgreSQL",
                    1,
                    DialectShownName
                ),
                new("src/QuickER.Provider.Sqlite/SqliteProvider.cs", "SQLite", 1, DialectShownName),
                new(
                    "src/QuickER.Runtime.EntityFrameworkCore/Runtime.EntityFrameworkCore.g.cs",
                    "MySql",
                    1,
                    DialectGeneratedRuntime
                ),
                new(
                    "src/QuickER.Runtime.EntityFrameworkCore/Runtime.EntityFrameworkCore.g.cs",
                    "Oracle",
                    1,
                    DialectGeneratedRuntime
                ),
                new(
                    "src/QuickER.Runtime.EntityFrameworkCore/Runtime.EntityFrameworkCore.g.cs",
                    "SqlServer",
                    1,
                    DialectGeneratedRuntime
                ),
                new(
                    "src/QuickER.Runtime.EntityFrameworkCore/Runtime.EntityFrameworkCore.g.cs",
                    "Sqlite",
                    2,
                    DialectGeneratedRuntime
                )
            ),
            // テーブル名を . で分ける・探す処理は SchemaQualifiedName（QuickER.Dialects）の外に写さない。第 1 引数が '.' か "." の
            // Split・IndexOf・LastIndexOf・Contains の呼び出しを、メソッドの名前で数える（テーブル名でない用途も理由つきで一覧へ）。
            // 生成ランタイムの EntitySaveMetadata.QuoteTableName の写しはこの範囲の外（DialectIdentifierTableTests の行 runtime-quote-* が固定）
            SourceRule.Forbid(
                "schema-qualified-name-dot-splits",
                "テーブル名を . で分ける・探すときは SchemaQualifiedName（QuickER.Dialects）を使う",
                ExceptGenerated(
                    SrcProjectsWhere(
                        "テーブル名を扱う QuickER.Dialects・QuickER.Model・QuickER.Provider*・QuickER.CodeGen.CSharp だけを見る",
                        name =>
                            name.StartsWith("QuickER.Dialects", StringComparison.Ordinal)
                            || name.StartsWith("QuickER.Model", StringComparison.Ordinal)
                            || name.StartsWith("QuickER.Provider", StringComparison.Ordinal)
                            || name.StartsWith("QuickER.CodeGen.CSharp", StringComparison.Ordinal)
                    ),
                    resourceAccessors: false
                ),
                GuardFinder.Nodes(node =>
                    node
                        is InvocationExpressionSyntax
                        {
                            Expression: MemberAccessExpressionSyntax
                            {
                                Name.Identifier.ValueText: "Split"
                                    or "IndexOf"
                                    or "LastIndexOf"
                                    or "Contains"
                            } member,
                        } invocation
                    && invocation.ArgumentList.Arguments.FirstOrDefault()?.Expression
                        is LiteralExpressionSyntax { Token.ValueText: "." }
                        ? member.Name.Identifier.ValueText
                        : null
                ),
                new(
                    "src/QuickER.Dialects/SchemaQualifiedName.cs",
                    "Contains",
                    1,
                    "規則の正本そのもの"
                ),
                new(
                    "src/QuickER.Dialects/SchemaQualifiedName.cs",
                    "IndexOf",
                    1,
                    "規則の正本そのもの"
                ),
                new(
                    "src/QuickER.CodeGen.CSharp/CSharpNamespaceValidator.cs",
                    "Split",
                    1,
                    "名前空間を区間に分ける（テーブル名ではない）"
                ),
                new(
                    "src/QuickER.CodeGen.CSharp/NamespaceLookup.cs",
                    "Contains",
                    1,
                    "名前空間の外側があるか（テーブル名ではない）"
                ),
                new(
                    "src/QuickER.CodeGen.CSharp/NamespaceLookup.cs",
                    "LastIndexOf",
                    1,
                    "名前空間の 1 つ外側へ進む（テーブル名ではない）"
                ),
                new(
                    "src/QuickER.CodeGen.CSharp/Queries/QueryConditionTypeChecker.cs",
                    "Contains",
                    1,
                    "簡易 DSL の数値のリテラルに小数点があるか（テーブル名ではない）"
                ),
                new(
                    "src/QuickER.CodeGen.CSharp/Queries/QueryConditionCSharpEmitter.cs",
                    "Contains",
                    1,
                    "簡易 DSL の数値のリテラルに小数点があるか（long の列のサフィックスを付けるか。テーブル名ではない）"
                )
            ),
            // 名前に置けない文字（C0 制御文字・DEL・Unicode の行区切り）の判定は Model の NameControlCharacters だけが持つ。
            // Provider の SqlComment・C# 生成の生成前診断とリテラルのエスケープ・ツールの入口がそれを通す。写しを置くと 1 か所だけ
            // 集合が変わり、DDL が断る名前を生成器やツールが通す（以前は Provider と CodeGen に「意図的な二重」の写しがあった）。
            // C0 の上限（' '・0x20・0x1F の比較）と DEL（0x7F）を同じ || の式に並べた形を、いちばん外側の || で 1 件と数える
            SourceRule.Forbid(
                "name-control-character-copies",
                "名前に置けない文字の判定は NameControlCharacters を通し、C0 と DEL の集合を写さない",
                ExceptGenerated(Src),
                GuardFinder.Nodes(DescribeControlCharacterSetCopy),
                new GuardKnown(
                    "src/QuickER.Model/NameControlCharacters.cs",
                    "C0 と DEL の判定",
                    1,
                    "判定の正本（NameControlCharacters.IsControlCharacter）そのもの（無くなると走査が空振りしている）"
                )
            ),
            // 方言の能力の宣言（SyncDialectCapabilities）のプロパティは初期化子（既定値）を持たない。required と初期化子は両立し、
            // 既定値が残ってもビルドは通るため、構文木で確かめる（required であることは SyncDialectCapabilitiesNoDefaultsTests が反射で見る）
            SourceRule.Forbid(
                "sync-capabilities-initializers",
                "方言の宣言に既定値を持たせない（規則 2）",
                SourceScope.Files("src", "src/QuickER.Provider/SyncDialectCapabilities.cs"),
                GuardFinder.Nodes(node =>
                    node
                        is PropertyDeclarationSyntax
                        {
                            Initializer: not null,
                            Parent: RecordDeclarationSyntax
                            {
                                Identifier.ValueText: "SyncDialectCapabilities"
                            },
                        } property
                        ? property.Identifier.ValueText
                        : null
                )
            ),
            // 方言の宣言をまとめる QuickER.Dialects は何も参照しない（依存ゼロ）。参照すると、それが参照する側（Model・Mcp）の
            // 依存へそのまま広がる。依存の 3 種類（PackageReference / ProjectReference / FrameworkReference）をすべて見る
            SourceRule.Forbid(
                "dialects-project-references",
                "方言の宣言は最下層に置き、何も参照しない（参照する側の依存の層を崩さない）",
                SourceScope.Files("src", "src/QuickER.Dialects/QuickER.Dialects.csproj"),
                GuardFinder.File(GuardReader.Xml, FindProjectReferences)
            ),
            // 列が NULL を持てるか（主キーの列は NULL 許容の印に依らず NOT NULL）の判定は ColumnNullability.AllowsNull だけが持つ。
            // 写しが DDL・同期スクリプト・差分・計画に散ると、1 か所だけ規則が変わって DDL と差分が食い違う。シンボルで
            // QuickER.Model.Column の IsPrimaryKey と IsNullable を同じ受け手で 1 つの式に組む最小の節を数える（読みの限界は
            // ColumnNullabilityCombinations の remarks：文をまたぐ組み合わせは拾わない）。例外は、主キーを NULL 許容と別の理由で
            // 外す「主キーでない NOT NULL の列」の判定だけ（主キーでない列では印がそのまま実効値で、AllowsNull だけでは値が決まらない）
            SourceRule.Forbid(
                "column-nullability-copies",
                "列が NULL を持てるかは ColumnNullability.AllowsNull で決め、IsPrimaryKey と IsNullable を組んで写さない",
                ExceptGenerated(Src)
                    .Except(
                        "QuickER.Model/ColumnNullability.cs",
                        "列の NULL 許容の判定の正本（ColumnNullability）そのもの"
                    ),
                GuardFinder.Symbols(ColumnNullabilityCombinations.Describe),
                new GuardKnown(
                    "src/QuickER.Provider/IdentityColumnComment.cs",
                    "!column.IsPrimaryKey && !column.IsNullable",
                    1,
                    "主キーでない NOT NULL の採番列の判定（主キーの採番列は生成コードの INSERT が送るので外れるのは主キーでない列だけ。主キーでない列では印がそのまま実効値）"
                ),
                new GuardKnown(
                    "src/QuickER.Gui/Services/MermaidExporter.cs",
                    "!column.IsNullable && !column.IsPrimaryKey",
                    1,
                    "Mermaid で落ちる NOT NULL の判定（Mermaid の取込は主キーの標識の列を NOT NULL に戻すので落ちるのは主キーでない列だけ。主キーでない列では印がそのまま実効値）"
                ),
                new GuardKnown(
                    "src/QuickER.Provider/DiagramTypeConverter.cs",
                    "LosesRowVersion(canonical, newType, to) && !column.IsNullable && !column.IsPrimaryKey",
                    1,
                    "方言切替で行バージョンを失う NOT NULL の列を NULL 許容へ倒す判定（主キーの列は倒さない。主キーでない列では印がそのまま実効値）"
                )
            ) with
            {
                // 空振りの検知：範囲の中の Column.IsNullable の読み取り（規則が調べる素材）が 60 以上見つかる（いまは 68。QuickER.Provider* は
                // 印を読まない＝規則 provider-column-nullability-raw-reads）
                Floor = new(
                    GuardFinder.Symbols(ColumnNullabilityCombinations.DescribeNullableRead),
                    60,
                    "Column.IsNullable の読み取り"
                ),
            },
        ];

    /// <summary>
    /// C0 制御文字の上限と DEL を同じ <c>||</c> の式に並べた形（名前に置けない文字の集合の写し）か。いちばん外側の <c>||</c> だけを数える
    /// </summary>
    /// <remarks>
    /// C0 の上限は空白（<c>' '</c>・<c>0x20</c>・<c>32</c>）か <c>0x1F</c>（<c>31</c>）のリテラル、DEL は <c>0x7F</c>（<c>127</c>）のリテラル
    /// （文字でも整数でも、<c>(char)</c> の変換の中でもよい）。値を定数のフィールドへ取ってから比べる形は拾わない（読みの限界）。
    /// </remarks>
    private static string? DescribeControlCharacterSetCopy(SyntaxNode node)
    {
        if (!node.IsKind(SyntaxKind.LogicalOrExpression))
        {
            return null;
        }

        // いちばん外側の || だけ（括弧を挟んでも外側に || があれば、そちらで数える）
        var parent = node.Parent;

        while (parent is ParenthesizedExpressionSyntax)
        {
            parent = parent.Parent;
        }

        if (parent is not null && parent.IsKind(SyntaxKind.LogicalOrExpression))
        {
            return null;
        }

        var values = node.DescendantNodes()
            .OfType<LiteralExpressionSyntax>()
            .Select(literal =>
                literal.Token.Value switch
                {
                    char ch => (int)ch,
                    int number => number,
                    _ => -1,
                }
            )
            .ToHashSet();

        return values.Contains(0x7F) && (values.Contains(0x20) || values.Contains(0x1F))
            ? "C0 と DEL の判定"
            : null;
    }

    /// <summary>範囲から、根の下の生成物（<c>*.g.cs</c>・<c>*.Designer.cs</c>）を 1 つずつ除く（いまあるファイルを列挙して除外にする）</summary>
    private static SourceScope ExceptGenerated(SourceScope scope, bool resourceAccessors = true) =>
        SourceFiles
            .Enumerate(scope.Root, "*" + scope.Extension)
            .Select(file => file.AreaRelativePath)
            .Where(path =>
                path.EndsWith(".g.cs", StringComparison.Ordinal)
                || (resourceAccessors && path.EndsWith(".Designer.cs", StringComparison.Ordinal))
            )
            .Order(StringComparer.Ordinal)
            .Aggregate(scope, (current, path) => current.Except(path, GeneratedSourceReason));

    /// <summary>src のうち、フォルダ（プロジェクト）の名前が条件に合うものだけ（ほかのプロジェクトのフォルダを 1 つずつ除く）</summary>
    /// <param name="reason">除く理由（範囲の形）</param>
    /// <param name="keep">残すプロジェクトのフォルダの名前の条件</param>
    private static SourceScope SrcProjectsWhere(string reason, Func<string, bool> keep) =>
        Directory
            .EnumerateDirectories(Path.Combine(SourceFiles.RepositoryRoot, "src"))
            .Select(directory => Path.GetFileName(directory))
            .Where(name => !keep(name))
            .Order(StringComparer.Ordinal)
            .Aggregate(Src, (scope, name) => scope.Except(name + "/", reason));

    /// <summary>既定名の組み立ての行（1 行に 1 件。何かは最初に一致した表記）</summary>
    private static IEnumerable<GuardFinding> FindConstraintNameCompositions(GuardFile file)
    {
        var lines = file.Text.Split('\n');

        for (var i = 0; i < lines.Length; i++)
        {
            if (ConstraintNameComposition.Match(lines[i]) is { Success: true } match)
            {
                yield return new GuardFinding(Regex.Replace(match.Value, @"\s+", " "), i + 1);
            }
        }
    }

    /// <summary>呼ばれる名前が <c>SynthesizeName</c> の呼び出しなら、含むメンバー（メソッド・プロパティ）の名前</summary>
    private static string? DescribeSynthesizeNameCall(SyntaxNode node) =>
        DescribeCallOf(node, "SynthesizeName");

    /// <summary>図の名前を検査なしで当てる関数の呼び出しなら、含むメンバー（メソッド・プロパティ）の名前</summary>
    private static string? DescribeNameApplyCall(SyntaxNode node) =>
        DescribeCallOf(node, "ApplyTableName")
        ?? DescribeCallOf(node, "ApplyName")
        ?? DescribeCallOf(node, "ApplyConstraintName");

    /// <summary>呼ばれる名前が <c>DefinesForeignKey</c> の呼び出しなら、含むメンバー（メソッド・プロパティ）の名前</summary>
    private static string? DescribeDefinesForeignKeyCall(SyntaxNode node) =>
        DescribeCallOf(node, "DefinesForeignKey");

    /// <summary>呼ばれる名前が <paramref name="methodName"/> の呼び出しなら、含むメンバー（メソッド・プロパティ）の名前</summary>
    /// <param name="node">構文の節</param>
    /// <param name="methodName">呼ばれる名前</param>
    private static string? DescribeCallOf(SyntaxNode node, string methodName) =>
        node is InvocationExpressionSyntax invocation
        && invocation.Expression switch
        {
            MemberAccessExpressionSyntax member => member.Name.Identifier.ValueText,
            MemberBindingExpressionSyntax binding => binding.Name.Identifier.ValueText,
            IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
            _ => null,
        } == methodName
            ? invocation
                .Ancestors()
                .OfType<MemberDeclarationSyntax>()
                .Select(member =>
                    member switch
                    {
                        MethodDeclarationSyntax method => method.Identifier.ValueText,
                        PropertyDeclarationSyntax property => property.Identifier.ValueText,
                        _ => null,
                    }
                )
                .FirstOrDefault(name => name is not null)
                ?? ""
            : null;

    /// <summary>素の比較・変換を含み、モデルの名前に触れる文（同じ文は 1 回だけ。何かは文の先頭 90 字）</summary>
    private static IEnumerable<GuardFinding> FindSchemaNameComparisons(GuardFile file)
    {
        var containers = new HashSet<(int Kind, Microsoft.CodeAnalysis.Text.TextSpan Span)>();

        foreach (var node in file.Nodes)
        {
            if (!IsSchemaNameComparisonOrConversion(node))
            {
                continue;
            }

            var container = SchemaNameContainerOf(node);

            if (container is null || !containers.Add((container.RawKind, container.Span)))
            {
                continue;
            }

            var text = string.Concat(container.DescendantTokens().Select(token => token.Text));

            if (SchemaNameModelName.IsMatch(text))
            {
                yield return new GuardFinding(
                    text.Length <= SchemaNameNeedleLength ? text : text[..SchemaNameNeedleLength],
                    GuardFile.LineOf(container)
                );
            }
        }
    }

    /// <summary>
    /// 比較・変換を含む単位（文。ただし if / while などの見出しの式の中なら、本体を含めずその式だけ。
    /// 文の外＝式本体のメンバー・フィールドの初期化子ならそのメンバー）
    /// </summary>
    private static SyntaxNode? SchemaNameContainerOf(SyntaxNode node)
    {
        foreach (var ancestor in node.Ancestors())
        {
            var header = ancestor switch
            {
                IfStatementSyntax statement => statement.Condition,
                WhileStatementSyntax statement => statement.Condition,
                DoStatementSyntax statement => statement.Condition,
                ForEachStatementSyntax statement => statement.Expression,
                SwitchStatementSyntax statement => statement.Expression,
                _ => null,
            };

            if (header is not null && header.Span.Contains(node.Span))
            {
                return header;
            }

            if (ancestor is StatementSyntax and not BlockSyntax)
            {
                return ancestor;
            }

            if (ancestor is MemberDeclarationSyntax)
            {
                return ancestor;
            }
        }

        return null;
    }

    /// <summary>比較の指定か大小・空白の変換か（比較の指定は修飾を除いた右端の 2 つの名前で見る）</summary>
    private static bool IsSchemaNameComparisonOrConversion(SyntaxNode node) =>
        node switch
        {
            MemberAccessExpressionSyntax access => SchemaNameComparisonOption.IsMatch(
                $"{RightmostName(access.Expression)}.{access.Name.Identifier.Text}"
            ),
            InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax access } =>
                SchemaNameConversions.Contains(access.Name.Identifier.Text),
            _ => false,
        };

    /// <summary>式の右端の単純名（<c>System.StringComparison</c> なら <c>StringComparison</c>。名前でなければ式そのもの）</summary>
    private static string RightmostName(ExpressionSyntax expression) =>
        expression switch
        {
            MemberAccessExpressionSyntax member => member.Name.Identifier.Text,
            AliasQualifiedNameSyntax alias => alias.Name.Identifier.Text,
            QualifiedNameSyntax qualified => qualified.Right.Identifier.Text,
            SimpleNameSyntax simple => simple.Identifier.Text,
            _ => expression.ToString(),
        };

    /// <summary>csproj の依存の参照（PackageReference / ProjectReference / FrameworkReference。何かは「要素名 Include」）</summary>
    private static IEnumerable<GuardFinding> FindProjectReferences(GuardFile file) =>
        XDocument
            .Parse(file.Text, LoadOptions.SetLineInfo)
            .Descendants()
            .Where(element =>
                element.Name.LocalName
                    is "PackageReference"
                        or "ProjectReference"
                        or "FrameworkReference"
            )
            .Select(element => new GuardFinding(
                $"{element.Name.LocalName} {(string?)element.Attribute("Include")}",
                ((IXmlLineInfo)element).LineNumber
            ));
}
