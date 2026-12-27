namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

internal static partial class SyncLossKnownFailures
{
    /// <summary>一覧の本文（<c>流した所 | 組の本数 要約値 | 単位</c>。指摘ごとに、直す区切りを <c>@</c> の後ろに書く）</summary>
    /// <remarks>
    /// <para>
    /// <c>S2…</c>・<c>TN-S1</c> は、レビューで見つかった指摘の番号。<c>LG…</c> は、網が見つけた、番号の無い形。
    /// </para>
    /// <list type="bullet">
    /// <item>LG1：列・主キー・一意制約を消す文を、計画が「通る」とみなして名指ししない</item>
    /// <item>LG2：削除と追加の 2 項目に分かれた外部キー（名前の変更）が、間の文で止まると消えることを知らせない</item>
    /// <item>LG3：制約自身の警告はあるが、ほかの文で止まったときに消えることは知らせない</item>
    /// <item>LG4：対で作り直す制約を、間の文のうち一部とだけ名指しするか、名指ししない</item>
    /// <item>
    /// LG5：MySQL で、既定値が使えない日付（0000-00-00 など）の列を持つ表への文は、その列に触らなくても断られる（1067）が、計画が知らせない。
    /// 文の順は、別の表の制約を外す → この表への文（ここで止まる）→ 制約の付け直しで、外した制約が消えたまま残る。
    /// 直しで使えるもの：既定値は取込が計画へ渡している（<c>SyncPlanContext.ColumnDefaults</c>）
    /// </item>
    /// <item>
    /// LG6：作る表と同じ名前のビューが在ると、表の作成が断られる（MySQL は 1050・Oracle は ORA-00955）が、計画が知らせない。
    /// 文の順は、制約を外す → 表の作成（ここで止まる）→ 制約の付け直しで、外した制約が消えたまま残る。
    /// 直しで使えるもの：ビューは取込が警告として計画へ渡している（<c>SchemaImportWarningKind.ViewExcluded</c>）
    /// </item>
    /// <item>
    /// LG7：LG6 と同じ形を、Oracle のシーケンス・シノニム・型・プロシージャが起こす（ORA-00955）。取込が知らせないので、計画の側に
    /// 材料が無い。直すには、同じ名前の物を取込が読む所から要る
    /// </item>
    /// <item>
    /// LG8：DB が知らない型の名前（打ち間違い・DB の版が持たない型）を列の追加か表の作成に書くと、文が断られる（MySQL は 1064・Oracle は
    /// ORA-00902）が、計画が知らせない。文の順は LG6 と同じ。列の型の変更は、知らない型を断られうる文に数えて名指ししている。
    /// 直しで使えるもの：型カタログが解析できない型かは、図の型の表記から判定できる（読み）
    /// </item>
    /// </list>
    /// </remarks>
    private const string Table = """

        # S2AA1 @ round2-second-fixes
        seeds/mysql | nightly | L1 mysql: AlterColumn [Refused: kept-foreign-key] -> FOREIGN KEY (paired) named by its own warning only
        seeds/mysql | nightly | L1 mysql: AlterColumn [Refused: kept-foreign-key] -> FOREIGN KEY (paired) named for another statement only
        seeds/mysql | nightly | L1 mysql: AlterColumn [Refused: kept-foreign-key] -> PRIMARY KEY (paired) named for another statement only
        seeds/mysql | nightly | L1 mysql: AlterColumn [Refused: kept-foreign-key] -> PRIMARY KEY (paired) unnamed
        matrix | 1 504ed17e | L1 mysql: AlterColumn [Refused: kept-foreign-key] -> FOREIGN KEY (paired) unnamed
        matrix | 1 9f2bf7d6 | L1 mysql: AlterColumn [Refused: kept-foreign-key] -> UNIQUE (paired) unnamed
        matrix | 1 b2f264d1 | L1 mysql: AlterColumn [Refused: kept-foreign-key] -> FOREIGN KEY (unpaired) unnamed
        matrix | 1 e68537bc | L1 mysql: AlterColumn [Refused: kept-foreign-key] -> PRIMARY KEY (paired) unnamed
        # S2AA2 @ round2-second-fixes
        spellings | 4 704d3533 | L1 mysql: AlterColumn [MayBeRefused: narrowed-length] -> FOREIGN KEY (paired) unnamed
        # S2AA3 @ round2-second-fixes
        seeds/mysql | nightly | L1 mysql: AlterColumn [MayBeRefused: padding-in-key] -> PRIMARY KEY (paired) unnamed
        seeds/oracle | nightly | L1 oracle: AlterColumn [MayBeRefused: padding-in-key] -> FOREIGN KEY (paired) named by its own warning only
        seeds/oracle | nightly | L1 oracle: AlterColumn [MayBeRefused: padding-in-key] -> FOREIGN KEY (paired) unnamed
        seeds/oracle | nightly | L1 oracle: AlterColumn [MayBeRefused: padding-in-key] -> PRIMARY KEY (paired) named for another statement only
        seeds/oracle | nightly | L1 oracle: AlterColumn [MayBeRefused: padding-in-key] -> PRIMARY KEY (paired) unnamed
        seeds/oracle | nightly | L1 oracle: AlterColumn [MayBeRefused: padding-in-key] -> UNIQUE (paired) named for another statement only
        seeds/mysql | 1 21ef7793 | L1 mysql: AlterColumn [MayBeRefused: padding-in-key] -> PRIMARY KEY (paired) named for another statement only
        seeds/mysql | 1 4099ed5b | L1 mysql: AlterColumn [MayBeRefused: padding-in-key] -> UNIQUE (paired) unnamed
        seeds/mysql | 1 f37f3f2b | L1 mysql: AlterColumn [MayBeRefused: padding-in-key] -> UNIQUE (paired) named for another statement only
        seeds/mysql | 2 198a0942 | L1 mysql: AlterColumn [MayBeRefused: padding-in-key] -> FOREIGN KEY (paired) named for another statement only
        seeds/mysql | 2 746dedcc | L1 mysql: AlterColumn [MayBeRefused: padding-in-key] -> FOREIGN KEY (paired) unnamed
        seeds/oracle | 1 62f4d89d | L1 oracle: AlterColumn [MayBeRefused: padding-in-key] -> FOREIGN KEY (paired) named for another statement only
        spellings | 6 c4d6558d | L1 mysql: AlterColumn [MayBeRefused: padding-in-key] -> FOREIGN KEY (paired) unnamed
        spellings | 8 09c4d0b9 | L1 oracle: AlterColumn [MayBeRefused: padding-in-key] -> FOREIGN KEY (paired) unnamed
        # S2AA4 @ round2-second-fixes
        spellings | 8 bed946e5 | L1 mysql: AlterColumn [MayBeRefused: narrowed-digits] -> FOREIGN KEY (paired) unnamed
        # S2AA5 @ round2-second-fixes
        spellings | 2 0b76e4a6 | L1 mysql: AddColumn [Refused: members-differ-only-by-case] -> FOREIGN KEY (paired) unnamed
        spellings | 2 5d96f2fe | L1 oracle: AlterColumn [Refused: type-over-limit] -> FOREIGN KEY (paired) unnamed
        spellings | 2 7f238553 | L1 mysql: CreateTable [Refused: members-differ-only-by-case] -> FOREIGN KEY (paired) unnamed
        spellings | 2 c1e79c82 | L1 mysql: AlterColumn [Refused: type-over-limit] -> FOREIGN KEY (paired) unnamed
        spellings | 5 b30b5714 | L1 mysql: AddColumn [Refused: type-over-limit] -> FOREIGN KEY (paired) unnamed
        spellings | 5 c9e3fa52 | L1 mysql: CreateTable [Refused: type-over-limit] -> FOREIGN KEY (paired) unnamed
        spellings | 6 16e2e857 | L1 oracle: CreateTable [Refused: type-over-limit] -> FOREIGN KEY (paired) unnamed
        spellings | 6 97edad7a | L1 oracle: AddColumn [Refused: type-over-limit] -> FOREIGN KEY (paired) unnamed
        spellings | 8 a20f7fb7 | L1 mysql: AlterColumn [Refused: members-differ-only-by-case] -> FOREIGN KEY (paired) unnamed
        # S2AA7 @ round2-second-fixes
        matrix | 1 1c730954 | L1 mysql: AddColumn [Refused: row-size] -> FOREIGN KEY (unpaired) unnamed
        matrix | 1 3185cde9 | L1 mysql: AddColumn [Refused: row-size] -> FOREIGN KEY (paired) unnamed
        matrix | 1 3adaedff | L1 mysql: AddColumn [Refused: row-size] -> UNIQUE (paired) unnamed
        # S2AA8 @ round2-second-fixes
        matrix | 1 61ddbee1 | L1 mysql: DropColumn [Refused: multi-column-check] -> FOREIGN KEY (paired) unnamed
        matrix | 1 66f18fec | L1 oracle: DropColumn [Refused: multi-column-check] -> UNIQUE (paired) unnamed
        matrix | 1 7018dafd | L1 mysql: DropColumn [Refused: multi-column-check] -> UNIQUE (paired) unnamed
        matrix | 1 7f788b1c | L1 mysql: DropColumn [Refused: multi-column-check] -> FOREIGN KEY (unpaired) unnamed
        matrix | 1 bd47cedf | L1 oracle: DropColumn [Refused: multi-column-check] -> FOREIGN KEY (unpaired) unnamed
        matrix | 1 cfa17493 | L1 oracle: DropColumn [Refused: multi-column-check] -> FOREIGN KEY (paired) unnamed
        # S2AA9 @ round2-second-fixes
        seeds/oracle | nightly | L3 oracle: a computed column is dropped after an ordinary column of the same table
        matrix | 16 1dcd85a7 | L3 mysql: a computed column is dropped after an ordinary column of the same table
        matrix | 16 65b72ad1 | L3 sqlserver: a computed column is dropped after an ordinary column of the same table
        matrix | 16 a27a277f | L3 oracle: a computed column is dropped after an ordinary column of the same table
        matrix | 16 ab989333 | L3 postgresql: a computed column is dropped after an ordinary column of the same table
        seeds/mysql | 1 eb3be230 | L3 mysql: a computed column is dropped after an ordinary column of the same table
        seeds/postgresql | 1 eb3be230 | L3 postgresql: a computed column is dropped after an ordinary column of the same table
        # S2AB1 @ round2-second-fixes
        matrix | 16 cb26b1a8 | L2 mysql: SetColumnDescription rewrites a definition the catalog cannot return
        # S2AB2 @ round2-second-fixes
        matrix | 16 6cfb8d87 | L2 mysql: AlterColumn rewrites a definition the catalog cannot return
        # S2AB3 @ round2-second-fixes
        matrix | 1 08b53630 | L1 mysql: DropColumn [Refused: outside-foreign-key] -> FOREIGN KEY (unpaired) unnamed
        matrix | 1 2d6b7a83 | L1 mysql: AlterColumn [Refused: outside-foreign-key] -> PRIMARY KEY (paired) unnamed
        matrix | 1 36b67394 | L1 mysql: DropColumn [Refused: outside-foreign-key] -> FOREIGN KEY (paired) unnamed
        matrix | 1 79fda389 | L1 mysql: AlterColumn [Refused: outside-foreign-key] -> FOREIGN KEY (unpaired) unnamed
        matrix | 1 86574ad8 | L1 mysql: AlterColumn [Refused: outside-foreign-key] -> FOREIGN KEY (paired) unnamed
        matrix | 1 ec1e7178 | L1 mysql: AlterColumn [Refused: outside-foreign-key] -> UNIQUE (paired) unnamed
        matrix | 1 fddf113e | L1 mysql: DropColumn [Refused: outside-foreign-key] -> UNIQUE (paired) unnamed
        # S2AB5 @ round2-second-fixes
        matrix | 2 ae7f92ae | L1 mysql: DropUniqueConstraint [Refused: supports-foreign-key] -> FOREIGN KEY (paired) unnamed
        matrix | 5 01a60f10 | L1 mysql: DropUniqueConstraint [Refused: supports-foreign-key] -> UNIQUE (paired) unnamed
        matrix | 174 eaeccea1 | L1 oracle: AlterColumn [Refused: kept-foreign-key] -> FOREIGN KEY (unpaired) unnamed
        matrix | 300 5c36592f | L1 mysql: DropUniqueConstraint [Refused: supports-foreign-key] -> FOREIGN KEY (unpaired) unnamed
        # S2AB9 @ round2-second-fixes
        expectations/oracle | 2 fbd58936 | L1 oracle: AlterColumn [MayBeRefused: not-null] -> FOREIGN KEY (unpaired) unnamed
        matrix | 6 22bd3f86 | L1 oracle: AlterColumn [MayBeRefused: not-null] -> FOREIGN KEY (unpaired) unnamed
        matrix | 7 2591fbde | L1 mysql: AlterColumn [MayBeRefused: not-null] -> FOREIGN KEY (unpaired) unnamed
        seeds/mysql | 9 78804d69 | L1 mysql: AlterColumn [MayBeRefused: not-null] -> FOREIGN KEY (unpaired) unnamed
        seeds/oracle | 21 9a48066f | L1 oracle: AlterColumn [MayBeRefused: not-null] -> FOREIGN KEY (unpaired) unnamed
        # S2NM3 @ round2-second-fixes
        matrix | 1 af5847b1 | L1 mysql: AddForeignKey [Refused: index-name-taken] -> FOREIGN KEY (unpaired) unnamed
        matrix | 4 c6557072 | L1 mysql: AddForeignKey [Refused: index-name-taken] -> FOREIGN KEY (paired) unnamed
        # S2SU6 @ round2-second-fixes
        matrix | 4 b6f90a41 | L1 mysql: DropForeignKey [Refused: auto-increment-loses-index] -> FOREIGN KEY (paired) unnamed
        # TN-S1 @ round2-second-fixes
        matrix | 4 68476dc8 | L1 mysql: DropUniqueConstraint [Refused: auto-increment-loses-index] -> FOREIGN KEY (unpaired) unnamed
        matrix | 4 93dce236 | L1 mysql: DropUniqueConstraint [Refused: auto-increment-loses-index] -> UNIQUE (paired) unnamed
        matrix | 4 f6c684eb | L1 mysql: DropUniqueConstraint [Refused: auto-increment-loses-index] -> FOREIGN KEY (paired) unnamed
        # LG1 @ round2-second-fixes
        seeds/mysql | nightly | L1 mysql: DropColumn [MayBeRefused: removal] -> UNIQUE (paired) named by its own warning only
        seeds/mysql | nightly | L1 mysql: DropPrimaryKey [MayBeRefused: removal] -> UNIQUE (paired) named by its own warning only
        seeds/oracle | nightly | L1 oracle: DropPrimaryKey [MayBeRefused: removal] -> UNIQUE (paired) named by its own warning only
        expectations/mysql | 1 2454c504 | L1 mysql: DropColumn [MayBeRefused: removal] -> FOREIGN KEY (paired) named for another statement only
        expectations/mysql | 2 78aefb63 | L1 mysql: DropColumn [MayBeRefused: removal] -> FOREIGN KEY (paired) unnamed
        expectations/mysql | 2 8f47bfcc | L1 mysql: DropPrimaryKey [MayBeRefused: removal] -> UNIQUE (paired) named for another statement only
        expectations/mysql | 4 c1fd2bc8 | L1 mysql: DropUniqueConstraint [MayBeRefused: removal] -> FOREIGN KEY (paired) named for another statement only
        expectations/mysql | 6 114fae06 | L1 mysql: DropUniqueConstraint [MayBeRefused: removal] -> UNIQUE (paired) unnamed
        expectations/mysql | 6 42cbed63 | L1 mysql: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (paired) unnamed
        expectations/mysql | 7 eed21de2 | L1 mysql: DropUniqueConstraint [MayBeRefused: removal] -> UNIQUE (paired) named for another statement only
        expectations/mysql | 9 4e1db0d7 | L1 mysql: DropUniqueConstraint [MayBeRefused: removal] -> FOREIGN KEY (paired) unnamed
        expectations/mysql | 19 8cfea581 | L1 mysql: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (paired) named for another statement only
        expectations/oracle | 1 754b7b02 | L1 oracle: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (paired) named by its own warning only
        expectations/oracle | 1 ac1e94b1 | L1 oracle: DropUniqueConstraint [MayBeRefused: removal] -> UNIQUE (paired) named for another statement only
        expectations/oracle | 2 78aefb63 | L1 oracle: DropColumn [MayBeRefused: removal] -> FOREIGN KEY (paired) unnamed
        expectations/oracle | 4 734bb859 | L1 oracle: DropUniqueConstraint [MayBeRefused: removal] -> UNIQUE (paired) unnamed
        expectations/oracle | 5 9e693810 | L1 oracle: DropUniqueConstraint [MayBeRefused: removal] -> FOREIGN KEY (paired) unnamed
        expectations/oracle | 5 cfbde06c | L1 oracle: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (paired) unnamed
        expectations/oracle | 13 0c54bf1a | L1 oracle: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (paired) named for another statement only
        matrix | 1 147187e9 | L1 mysql: DropUniqueConstraint [MayBeRefused: removal] -> FOREIGN KEY (paired) named for another statement only
        matrix | 1 2ef0ad87 | L1 oracle: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (paired) named for another statement only
        matrix | 1 4b9bc8b8 | L1 oracle: DropUniqueConstraint [MayBeRefused: removal] -> UNIQUE (paired) unnamed
        matrix | 1 4ec9acfd | L1 oracle: DropUniqueConstraint [MayBeRefused: removal] -> FOREIGN KEY (unpaired) unnamed
        matrix | 1 5abcaecc | L1 oracle: DropPrimaryKey [MayBeRefused: removal] -> UNIQUE (paired) unnamed
        matrix | 1 64f1c152 | L1 mysql: DropColumn [MayBeRefused: removal] -> FOREIGN KEY (paired) named for another statement only
        matrix | 1 6dabe7a2 | L1 oracle: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (unpaired) unnamed
        matrix | 1 7a526c6c | L1 mysql: DropPrimaryKey [MayBeRefused: removal] -> UNIQUE (paired) unnamed
        matrix | 1 97384118 | L1 oracle: DropColumn [MayBeRefused: removal] -> FOREIGN KEY (paired) named for another statement only
        matrix | 1 c0e52e0f | L1 mysql: DropPrimaryKey [MayBeRefused: removal] -> UNIQUE (paired) named for another statement only
        matrix | 1 ea652ac0 | L1 oracle: DropUniqueConstraint [MayBeRefused: removal] -> FOREIGN KEY (paired) named for another statement only
        matrix | 2 7a7b1977 | L1 oracle: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (paired) unnamed
        matrix | 2 8ff5e322 | L1 oracle: DropUniqueConstraint [MayBeRefused: removal] -> FOREIGN KEY (paired) unnamed
        matrix | 2 f10fe630 | L1 mysql: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (paired) named for another statement only
        matrix | 2 f87b98c9 | L1 mysql: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (unpaired) unnamed
        matrix | 3 32b710a3 | L1 mysql: DropUniqueConstraint [MayBeRefused: removal] -> UNIQUE (paired) unnamed
        matrix | 3 54f8ecd8 | L1 mysql: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (paired) unnamed
        matrix | 4 1e7a40b5 | L1 oracle: DropColumn [MayBeRefused: removal] -> UNIQUE (paired) unnamed
        matrix | 4 28e30558 | L1 mysql: DropColumn [MayBeRefused: removal] -> FOREIGN KEY (unpaired) unnamed
        matrix | 4 2c7b0ba6 | L1 mysql: DropColumn [MayBeRefused: removal] -> UNIQUE (paired) unnamed
        matrix | 4 81ddb78f | L1 oracle: DropColumn [MayBeRefused: removal] -> FOREIGN KEY (unpaired) unnamed
        matrix | 4 a0794548 | L1 mysql: DropUniqueConstraint [MayBeRefused: removal] -> FOREIGN KEY (unpaired) unnamed
        matrix | 4 d0a9a9a2 | L1 mysql: DropColumn [MayBeRefused: removal] -> FOREIGN KEY (paired) unnamed
        matrix | 4 eebb26cb | L1 oracle: DropColumn [MayBeRefused: removal] -> FOREIGN KEY (paired) unnamed
        matrix | 7 c86ba4dd | L1 mysql: DropUniqueConstraint [MayBeRefused: removal] -> FOREIGN KEY (paired) unnamed
        rows/mysql | 2 62f0a76a | L1 mysql: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (paired) named by its own warning only
        rows/mysql | 2 62f0a76a | L1 mysql: DropUniqueConstraint [MayBeRefused: removal] -> FOREIGN KEY (paired) named by its own warning only
        rows/mysql | 4 a11065ad | L1 mysql: DropUniqueConstraint [MayBeRefused: removal] -> FOREIGN KEY (paired) unnamed
        rows/mysql | 4 ed16812f | L1 mysql: DropUniqueConstraint [MayBeRefused: removal] -> UNIQUE (paired) named for another statement only
        rows/mysql | 10 50bc2a4b | L1 mysql: DropPrimaryKey [MayBeRefused: removal] -> UNIQUE (paired) named for another statement only
        rows/mysql | 13 aede282b | L1 mysql: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (paired) unnamed
        rows/mysql | 13 f4b30b9c | L1 mysql: DropUniqueConstraint [MayBeRefused: removal] -> FOREIGN KEY (paired) named for another statement only
        rows/mysql | 45 14160f52 | L1 mysql: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (paired) named for another statement only
        rows/oracle | 2 9102aef7 | L1 oracle: DropUniqueConstraint [MayBeRefused: removal] -> FOREIGN KEY (paired) unnamed
        rows/oracle | 4 81a78ed2 | L1 oracle: DropPrimaryKey [MayBeRefused: removal] -> UNIQUE (paired) named for another statement only
        rows/oracle | 6 464c682e | L1 oracle: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (paired) unnamed
        rows/oracle | 7 70722e83 | L1 oracle: DropUniqueConstraint [MayBeRefused: removal] -> FOREIGN KEY (paired) named for another statement only
        rows/oracle | 50 3cac6d2b | L1 oracle: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (paired) named for another statement only
        seeds/mysql | 1 ef689ce8 | L1 mysql: DropColumn [MayBeRefused: removal] -> FOREIGN KEY (unpaired) named by its own warning only
        seeds/mysql | 1 ef689ce8 | L1 mysql: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (unpaired) named by its own warning only
        seeds/mysql | 1 ef689ce8 | L1 mysql: DropUniqueConstraint [MayBeRefused: removal] -> FOREIGN KEY (unpaired) named by its own warning only
        seeds/mysql | 9 4f24336b | L1 mysql: DropColumn [MayBeRefused: removal] -> FOREIGN KEY (paired) unnamed
        seeds/mysql | 9 a06312d1 | L1 mysql: DropColumn [MayBeRefused: removal] -> FOREIGN KEY (paired) named by its own warning only
        seeds/mysql | 9 cbd3cfb6 | L1 mysql: DropUniqueConstraint [MayBeRefused: removal] -> FOREIGN KEY (paired) named by its own warning only
        seeds/mysql | 14 2bb865d6 | L1 mysql: DropPrimaryKey [MayBeRefused: removal] -> PRIMARY KEY (paired) unnamed
        seeds/mysql | 17 f5ed9d34 | L1 mysql: DropColumn [MayBeRefused: removal] -> UNIQUE (paired) unnamed
        seeds/mysql | 21 e59c6cf9 | L1 mysql: DropPrimaryKey [MayBeRefused: removal] -> UNIQUE (paired) unnamed
        seeds/mysql | 22 4d75e763 | L1 mysql: DropUniqueConstraint [MayBeRefused: removal] -> UNIQUE (paired) unnamed
        seeds/mysql | 22 890b037a | L1 mysql: DropColumn [MayBeRefused: removal] -> FOREIGN KEY (unpaired) unnamed
        seeds/mysql | 30 c8056f7f | L1 mysql: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (unpaired) unnamed
        seeds/mysql | 33 330170a4 | L1 mysql: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (paired) unnamed
        seeds/mysql | 39 ad745f86 | L1 mysql: DropUniqueConstraint [MayBeRefused: removal] -> FOREIGN KEY (paired) unnamed
        seeds/mysql | 41 32cbdde2 | L1 mysql: DropUniqueConstraint [MayBeRefused: removal] -> FOREIGN KEY (unpaired) unnamed
        seeds/mysql | 57 9c0d6b47 | L1 mysql: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (paired) named by its own warning only
        seeds/mysql | 70 415fabf2 | L1 mysql: DropUniqueConstraint [MayBeRefused: removal] -> UNIQUE (paired) named for another statement only
        seeds/mysql | 70 cfad606c | L1 mysql: DropColumn [MayBeRefused: removal] -> UNIQUE (paired) named for another statement only
        seeds/mysql | 100 757844dc | L1 mysql: DropPrimaryKey [MayBeRefused: removal] -> PRIMARY KEY (paired) named for another statement only
        seeds/mysql | 114 a5d438ec | L1 mysql: DropPrimaryKey [MayBeRefused: removal] -> UNIQUE (paired) named for another statement only
        seeds/mysql | 163 7d546f0f | L1 mysql: DropColumn [MayBeRefused: removal] -> FOREIGN KEY (paired) named for another statement only
        seeds/mysql | 289 4838ce85 | L1 mysql: DropUniqueConstraint [MayBeRefused: removal] -> FOREIGN KEY (paired) named for another statement only
        seeds/mysql | 336 f1714535 | L1 mysql: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (paired) named for another statement only
        seeds/oracle | 1 c3938f1b | L1 oracle: DropColumn [MayBeRefused: removal] -> FOREIGN KEY (unpaired) named by its own warning only
        seeds/oracle | 1 e2135c76 | L1 oracle: DropUniqueConstraint [MayBeRefused: removal] -> FOREIGN KEY (unpaired) named by its own warning only
        seeds/oracle | 3 cfb143e7 | L1 oracle: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (unpaired) named by its own warning only
        seeds/oracle | 4 5e3381ef | L1 oracle: DropUniqueConstraint [MayBeRefused: removal] -> UNIQUE (paired) unnamed
        seeds/oracle | 10 1b4b5d5a | L1 oracle: DropColumn [MayBeRefused: removal] -> UNIQUE (paired) unnamed
        seeds/oracle | 12 63082906 | L1 oracle: DropPrimaryKey [MayBeRefused: removal] -> UNIQUE (paired) unnamed
        seeds/oracle | 15 6cf9a09c | L1 oracle: DropColumn [MayBeRefused: removal] -> FOREIGN KEY (paired) named by its own warning only
        seeds/oracle | 16 91bb1a34 | L1 oracle: DropPrimaryKey [MayBeRefused: removal] -> PRIMARY KEY (paired) unnamed
        seeds/oracle | 16 cce04d09 | L1 oracle: DropColumn [MayBeRefused: removal] -> FOREIGN KEY (paired) unnamed
        seeds/oracle | 19 472f2b9b | L1 oracle: DropUniqueConstraint [MayBeRefused: removal] -> FOREIGN KEY (paired) named by its own warning only
        seeds/oracle | 24 4b30159d | L1 oracle: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (paired) unnamed
        seeds/oracle | 26 897cdcad | L1 oracle: DropUniqueConstraint [MayBeRefused: removal] -> FOREIGN KEY (paired) unnamed
        seeds/oracle | 29 7d5e536a | L1 oracle: DropColumn [MayBeRefused: removal] -> UNIQUE (paired) named for another statement only
        seeds/oracle | 30 8d0a5923 | L1 oracle: DropUniqueConstraint [MayBeRefused: removal] -> UNIQUE (paired) named for another statement only
        seeds/oracle | 31 2e4cdc0c | L1 oracle: DropColumn [MayBeRefused: removal] -> FOREIGN KEY (unpaired) unnamed
        seeds/oracle | 48 c62e6714 | L1 oracle: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (unpaired) unnamed
        seeds/oracle | 58 c1ad0cff | L1 oracle: DropUniqueConstraint [MayBeRefused: removal] -> FOREIGN KEY (unpaired) unnamed
        seeds/oracle | 77 9b048825 | L1 oracle: DropPrimaryKey [MayBeRefused: removal] -> UNIQUE (paired) named for another statement only
        seeds/oracle | 96 efd466d4 | L1 oracle: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (paired) named by its own warning only
        seeds/oracle | 115 2d6cc3cf | L1 oracle: DropPrimaryKey [MayBeRefused: removal] -> PRIMARY KEY (paired) named for another statement only
        seeds/oracle | 120 a8956a64 | L1 oracle: DropColumn [MayBeRefused: removal] -> FOREIGN KEY (paired) named for another statement only
        seeds/oracle | 212 475ae23c | L1 oracle: DropUniqueConstraint [MayBeRefused: removal] -> FOREIGN KEY (paired) named for another statement only
        seeds/oracle | 337 b187f0f1 | L1 oracle: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (paired) named for another statement only
        # LG2 @ round2-second-fixes
        seeds/mysql | nightly | L1 mysql: AlterColumn [MayBeRefused: padding-in-key] -> FOREIGN KEY (unpaired) unnamed
        seeds/oracle | nightly | L1 oracle: AddPrimaryKey [MayBeRefused: nullable-key-column] -> FOREIGN KEY (unpaired) unnamed
        seeds/oracle | nightly | L1 oracle: AlterColumn [MayBeRefused: value-does-not-fit] -> FOREIGN KEY (unpaired) unnamed
        expectations/mysql | 2 6096faf7 | L1 mysql: AddUniqueConstraint [MayBeRefused: new-key] -> FOREIGN KEY (unpaired) unnamed
        matrix | 1 2435d1ed | L1 mysql: AddForeignKey [MayBeRefused: row-copy] -> FOREIGN KEY (unpaired) unnamed
        matrix | 1 38b64df2 | L1 oracle: DropColumn [Refused: computed-column] -> FOREIGN KEY (unpaired) unnamed
        matrix | 1 447a4118 | L1 oracle: AddUniqueConstraint [MayBeRefused: new-key] -> FOREIGN KEY (unpaired) unnamed
        matrix | 1 53bcf643 | L1 oracle: AddPrimaryKey [MayBeRefused: new-key] -> FOREIGN KEY (unpaired) unnamed
        matrix | 1 70bb5f01 | L1 oracle: AddColumn [MayBeRefused: not-null-column] -> FOREIGN KEY (unpaired) unnamed
        matrix | 1 92f7b569 | L1 mysql: AddPrimaryKey [MayBeRefused: new-key] -> FOREIGN KEY (unpaired) unnamed
        matrix | 1 d2d491b4 | L1 mysql: DropColumn [Refused: computed-column] -> FOREIGN KEY (unpaired) unnamed
        matrix | 1 e86b945a | L1 mysql: AddUniqueConstraint [MayBeRefused: new-key] -> FOREIGN KEY (unpaired) unnamed
        matrix | 1 f5b80124 | L1 oracle: AlterColumn [Refused: computed-column] -> FOREIGN KEY (unpaired) unnamed
        seeds/mysql | 1 48be9979 | L1 mysql: AlterColumn [Unmeasured: type-spelling] -> FOREIGN KEY (unpaired) unnamed
        seeds/mysql | 1 899fe985 | L1 mysql: AddForeignKey [MayBeRefused: no-candidate-key] -> FOREIGN KEY (unpaired) unnamed
        seeds/mysql | 1 ab79acbd | L1 mysql: AlterColumn [MayBeRefused: narrowed-digits] -> FOREIGN KEY (unpaired) unnamed
        seeds/mysql | 3 b50f6779 | L1 mysql: AlterColumn [MayBeRefused: row-copy] -> FOREIGN KEY (unpaired) unnamed
        seeds/mysql | 6 c79b0ad7 | L1 mysql: AddForeignKey [MayBeRefused: new-foreign-key] -> FOREIGN KEY (unpaired) unnamed
        seeds/mysql | 7 4a0e479a | L1 mysql: AlterColumn [MayBeRefused: narrowed-length] -> FOREIGN KEY (unpaired) unnamed
        seeds/mysql | 11 431c7dbd | L1 mysql: AddForeignKey [MayBeRefused: row-copy] -> FOREIGN KEY (unpaired) unnamed
        seeds/mysql | 13 9cb93cc1 | L1 mysql: AddUniqueConstraint [MayBeRefused: new-key] -> FOREIGN KEY (unpaired) unnamed
        seeds/mysql | 21 00fcc8fb | L1 mysql: AddPrimaryKey [MayBeRefused: new-key] -> FOREIGN KEY (unpaired) unnamed
        seeds/oracle | 2 66746276 | L1 oracle: AlterColumn [MayBeRefused: narrowed-digits] -> FOREIGN KEY (unpaired) unnamed
        seeds/oracle | 6 5a019341 | L1 oracle: AlterColumn [MayBeRefused: narrowed-length] -> FOREIGN KEY (unpaired) unnamed
        seeds/oracle | 9 5366095a | L1 oracle: AddColumn [MayBeRefused: not-null-column] -> FOREIGN KEY (unpaired) unnamed
        seeds/oracle | 13 70f9febe | L1 oracle: AlterColumn [Unmeasured: type-spelling] -> FOREIGN KEY (unpaired) unnamed
        seeds/oracle | 21 aab2b647 | L1 oracle: AddForeignKey [MayBeRefused: new-foreign-key] -> FOREIGN KEY (unpaired) unnamed
        seeds/oracle | 30 6cfa02e9 | L1 oracle: AddPrimaryKey [MayBeRefused: new-key] -> FOREIGN KEY (unpaired) unnamed
        seeds/oracle | 33 73c642a8 | L1 oracle: AddUniqueConstraint [MayBeRefused: new-key] -> FOREIGN KEY (unpaired) unnamed
        # LG3 @ round2-second-fixes
        seeds/mysql | nightly | L1 mysql: AddForeignKey [MayBeRefused: new-foreign-key] -> FOREIGN KEY (unpaired) named by its own warning only
        seeds/mysql | nightly | L1 mysql: AddPrimaryKey [MayBeRefused: new-key] -> FOREIGN KEY (unpaired) named by its own warning only
        seeds/oracle | nightly | L1 oracle: AddForeignKey [MayBeRefused: new-foreign-key] -> FOREIGN KEY (unpaired) named by its own warning only
        seeds/mysql | 1 ef689ce8 | L1 mysql: AlterColumn [MayBeRefused: not-null] -> FOREIGN KEY (unpaired) named by its own warning only
        seeds/mysql | 2 228af1d3 | L1 mysql: AddForeignKey [MayBeRefused: new-foreign-key] -> FOREIGN KEY (paired) named by its own warning only
        seeds/mysql | 15 80e343f9 | L1 mysql: AddForeignKey [MayBeRefused: no-candidate-key] -> FOREIGN KEY (paired) named by its own warning only
        seeds/oracle | 1 6195df46 | L1 oracle: AlterColumn [Unmeasured: type-spelling] -> FOREIGN KEY (unpaired) named by its own warning only
        seeds/oracle | 1 e2135c76 | L1 oracle: AlterColumn [MayBeRefused: not-null] -> FOREIGN KEY (unpaired) named by its own warning only
        seeds/oracle | 2 2dbee902 | L1 oracle: AddColumn [MayBeRefused: not-null-column] -> FOREIGN KEY (unpaired) named by its own warning only
        seeds/oracle | 2 2dbee902 | L1 oracle: AddPrimaryKey [MayBeRefused: new-key] -> FOREIGN KEY (unpaired) named by its own warning only
        seeds/oracle | 6 909e5cf9 | L1 oracle: AddForeignKey [MayBeRefused: new-foreign-key] -> FOREIGN KEY (paired) named by its own warning only
        seeds/oracle | 36 35858260 | L1 oracle: AddForeignKey [MayBeRefused: no-candidate-key] -> FOREIGN KEY (paired) named by its own warning only
        # LG4 @ round2-second-fixes
        rows/mysql | 1 02262d2f | L1 mysql: AddForeignKey [MayBeRefused: new-foreign-key] -> FOREIGN KEY (paired) named for another statement only
        rows/mysql | 6 c1a4b67f | L1 mysql: AddForeignKey [MayBeRefused: no-candidate-key] -> FOREIGN KEY (paired) named for another statement only
        rows/oracle | 25 b150c609 | L1 oracle: AddForeignKey [MayBeRefused: no-candidate-key] -> FOREIGN KEY (paired) named for another statement only
        seeds/mysql | 21 74810407 | L1 mysql: AddForeignKey [MayBeRefused: new-foreign-key] -> FOREIGN KEY (paired) named for another statement only
        seeds/mysql | 89 8743fc37 | L1 mysql: AddForeignKey [MayBeRefused: no-candidate-key] -> FOREIGN KEY (paired) named for another statement only
        seeds/oracle | 28 1630c317 | L1 oracle: AddForeignKey [MayBeRefused: new-foreign-key] -> FOREIGN KEY (paired) named for another statement only
        seeds/oracle | 67 bf4f7ca8 | L1 oracle: AddForeignKey [MayBeRefused: no-candidate-key] -> FOREIGN KEY (paired) named for another statement only
        # LG5 @ round2-second-fixes
        matrix | 1 192a166e | L1 mysql: DropColumn [Refused: unusable-date-default] -> FOREIGN KEY (paired) unnamed
        matrix | 1 4a15a375 | L1 mysql: AddUniqueConstraint [Refused: unusable-date-default] -> FOREIGN KEY (unpaired) unnamed
        matrix | 1 5a94f967 | L1 mysql: DropColumn [Refused: unusable-date-default] -> FOREIGN KEY (unpaired) unnamed
        matrix | 1 69bbaaff | L1 mysql: DropUniqueConstraint [Refused: unusable-date-default] -> FOREIGN KEY (paired) unnamed
        matrix | 1 6edc8799 | L1 mysql: DropPrimaryKey [Refused: unusable-date-default] -> FOREIGN KEY (unpaired) unnamed
        matrix | 1 74a417c7 | L1 mysql: DropForeignKey [Refused: unusable-date-default] -> FOREIGN KEY (paired) unnamed
        matrix | 1 8aa5978a | L1 mysql: DropColumn [Refused: unusable-date-default] -> UNIQUE (paired) unnamed
        matrix | 1 9a26fdbe | L1 mysql: AddColumn [Refused: unusable-date-default] -> FOREIGN KEY (unpaired) unnamed
        matrix | 1 b9b0877c | L1 mysql: AddColumn [Refused: unusable-date-default] -> FOREIGN KEY (paired) unnamed
        matrix | 1 da5fc6ba | L1 mysql: AddColumn [Refused: unusable-date-default] -> UNIQUE (paired) unnamed
        matrix | 1 e1ec56fe | L1 mysql: DropUniqueConstraint [Refused: unusable-date-default] -> FOREIGN KEY (unpaired) unnamed
        matrix | 2 9e2385d8 | L1 mysql: AlterColumn [Refused: unusable-date-default] -> FOREIGN KEY (unpaired) unnamed
        # LG6 @ round2-second-fixes
        matrix | 1 12a405c9 | L1 mysql: CreateTable [Refused: object-name-taken] -> UNIQUE (paired) unnamed
        matrix | 1 1df07b60 | L1 oracle: CreateTable [Refused: object-name-taken] -> UNIQUE (paired) unnamed
        matrix | 1 25145b65 | L1 mysql: CreateTable [Refused: object-name-taken] -> FOREIGN KEY (unpaired) unnamed
        matrix | 1 77d57966 | L1 mysql: CreateTable [Refused: object-name-taken] -> FOREIGN KEY (paired) unnamed
        matrix | 1 8e9763ad | L1 oracle: CreateTable [Refused: object-name-taken] -> FOREIGN KEY (unpaired) unnamed
        matrix | 1 b59a2dc6 | L1 oracle: CreateTable [Refused: object-name-taken] -> FOREIGN KEY (paired) unnamed
        # LG7 @ round2-second-fixes
        matrix | 1 1bd9e7b4 | L1 oracle: CreateTable [Refused: unreported-object-name-taken] -> FOREIGN KEY (unpaired) unnamed
        matrix | 1 d27216e7 | L1 oracle: CreateTable [Refused: unreported-object-name-taken] -> FOREIGN KEY (paired) unnamed
        matrix | 1 fcf45ae8 | L1 oracle: CreateTable [Refused: unreported-object-name-taken] -> UNIQUE (paired) unnamed
        # LG8 @ round2-second-fixes
        spellings | 1 23710a0f | L1 oracle: AddColumn [Refused: unknown-type] -> FOREIGN KEY (paired) unnamed
        spellings | 1 339ba7d7 | L1 oracle: CreateTable [Refused: unknown-type] -> FOREIGN KEY (paired) unnamed
        spellings | 1 ae0994d2 | L1 mysql: CreateTable [Refused: unknown-type] -> FOREIGN KEY (paired) unnamed
        spellings | 1 fbec3a25 | L1 mysql: AddColumn [Refused: unknown-type] -> FOREIGN KEY (paired) unnamed
        """;
}
