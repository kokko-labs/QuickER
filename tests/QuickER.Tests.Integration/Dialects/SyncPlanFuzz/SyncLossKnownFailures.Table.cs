namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

internal static partial class SyncLossKnownFailures
{
    /// <summary>一覧の本文（<c>流した所 | 組の本数 要約値 | 単位</c>。指摘ごとに、直す区切りを <c>@</c> の後ろに書く）</summary>
    /// <remarks>
    /// <para>
    /// <c>S2…</c> は、レビューで見つかった指摘の番号。<c>LG…</c> は、網が見つけた、番号の無い形。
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
        matrix | 1 504ed17e | L1 mysql: AlterColumn [Refused: kept-foreign-key] -> FOREIGN KEY (paired) unnamed
        matrix | 1 9f2bf7d6 | L1 mysql: AlterColumn [Refused: kept-foreign-key] -> UNIQUE (paired) unnamed
        matrix | 1 b2f264d1 | L1 mysql: AlterColumn [Refused: kept-foreign-key] -> FOREIGN KEY (unpaired) unnamed
        matrix | 1 e68537bc | L1 mysql: AlterColumn [Refused: kept-foreign-key] -> PRIMARY KEY (paired) unnamed
        # S2AA2 @ round2-second-fixes
        spellings | 4 704d3533 | L1 mysql: AlterColumn [MayBeRefused: narrowed-length] -> FOREIGN KEY (paired) unnamed
        # S2AA3 @ round2-second-fixes
        seeds/mysql | nightly | L1 mysql: AlterColumn [MayBeRefused: padding-in-key] -> PRIMARY KEY (paired) unnamed
        seeds/oracle | nightly | L1 oracle: AlterColumn [MayBeRefused: padding-in-key] -> FOREIGN KEY (paired) unnamed
        seeds/oracle | nightly | L1 oracle: AlterColumn [MayBeRefused: padding-in-key] -> PRIMARY KEY (paired) named for another statement only
        seeds/oracle | nightly | L1 oracle: AlterColumn [MayBeRefused: padding-in-key] -> PRIMARY KEY (paired) unnamed
        seeds/oracle | nightly | L1 oracle: AlterColumn [MayBeRefused: padding-in-key] -> UNIQUE (paired) named for another statement only
        seeds/mysql | 1 21ef7793 | L1 mysql: AlterColumn [MayBeRefused: padding-in-key] -> PRIMARY KEY (paired) named for another statement only
        seeds/mysql | 1 4099ed5b | L1 mysql: AlterColumn [MayBeRefused: padding-in-key] -> UNIQUE (paired) unnamed
        seeds/mysql | 1 f37f3f2b | L1 mysql: AlterColumn [MayBeRefused: padding-in-key] -> UNIQUE (paired) named for another statement only
        seeds/mysql | 2 198a0942 | L1 mysql: AlterColumn [MayBeRefused: padding-in-key] -> FOREIGN KEY (paired) named for another statement only
        seeds/mysql | 2 746dedcc | L1 mysql: AlterColumn [MayBeRefused: padding-in-key] -> FOREIGN KEY (paired) unnamed
        seeds/oracle | 1 5f193b35 | L1 oracle: AlterColumn [MayBeRefused: padding-in-key] -> FOREIGN KEY (unpaired) unnamed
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
        matrix | 332 c7e526e0 | L1 mysql: DropUniqueConstraint [Refused: supports-foreign-key] -> FOREIGN KEY (unpaired) unnamed
        # S2AB9 @ round2-second-fixes
        expectations/mysql | 2 fbd58936 | L1 mysql: AlterColumn [MayBeRefused: not-null] -> FOREIGN KEY (unpaired) unnamed
        expectations/oracle | 2 fbd58936 | L1 oracle: AlterColumn [MayBeRefused: not-null] -> FOREIGN KEY (unpaired) unnamed
        matrix | 6 22bd3f86 | L1 oracle: AlterColumn [MayBeRefused: not-null] -> FOREIGN KEY (unpaired) unnamed
        matrix | 8 893a02fa | L1 mysql: AlterColumn [MayBeRefused: not-null] -> FOREIGN KEY (unpaired) unnamed
        seeds/mysql | 31 47553876 | L1 mysql: AlterColumn [MayBeRefused: not-null] -> FOREIGN KEY (unpaired) unnamed
        seeds/oracle | 17 95bd5975 | L1 oracle: AlterColumn [MayBeRefused: not-null] -> FOREIGN KEY (unpaired) unnamed
        # S2NM3 @ round2-second-fixes
        matrix | 1 af5847b1 | L1 mysql: AddForeignKey [Refused: index-name-taken] -> FOREIGN KEY (unpaired) unnamed
        matrix | 4 c6557072 | L1 mysql: AddForeignKey [Refused: index-name-taken] -> FOREIGN KEY (paired) unnamed
        # S2SU6 @ round2-second-fixes
        matrix | 4 b6f90a41 | L1 mysql: DropForeignKey [Refused: auto-increment-loses-index] -> FOREIGN KEY (paired) unnamed
        # LG1 @ round2-second-fixes
        seeds/mysql | nightly | L1 mysql: DropColumn [MayBeRefused: removal] -> UNIQUE (paired) named by its own warning only
        seeds/mysql | nightly | L1 mysql: DropPrimaryKey [MayBeRefused: removal] -> UNIQUE (paired) named by its own warning only
        expectations/mysql | 2 2b90b4f8 | L1 mysql: DropUniqueConstraint [MayBeRefused: removal] -> FOREIGN KEY (unpaired) unnamed
        expectations/mysql | 2 78aefb63 | L1 mysql: DropColumn [MayBeRefused: removal] -> FOREIGN KEY (paired) unnamed
        expectations/mysql | 2 edb8ee85 | L1 mysql: DropColumn [MayBeRefused: removal] -> FOREIGN KEY (paired) named for another statement only
        expectations/mysql | 5 15a63b6b | L1 mysql: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (paired) unnamed
        expectations/mysql | 5 462842ad | L1 mysql: DropUniqueConstraint [MayBeRefused: removal] -> FOREIGN KEY (paired) named for another statement only
        expectations/mysql | 5 a10dc717 | L1 mysql: DropUniqueConstraint [MayBeRefused: removal] -> UNIQUE (paired) named for another statement only
        expectations/mysql | 6 bc7cf15b | L1 mysql: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (unpaired) unnamed
        expectations/mysql | 7 95ac1af4 | L1 mysql: DropUniqueConstraint [MayBeRefused: removal] -> UNIQUE (paired) unnamed
        expectations/mysql | 9 4e1db0d7 | L1 mysql: DropUniqueConstraint [MayBeRefused: removal] -> FOREIGN KEY (paired) unnamed
        expectations/mysql | 17 a87d1a56 | L1 mysql: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (paired) named for another statement only
        expectations/oracle | 1 754b7b02 | L1 oracle: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (paired) named by its own warning only
        expectations/oracle | 1 ac1e94b1 | L1 oracle: DropUniqueConstraint [MayBeRefused: removal] -> UNIQUE (paired) named for another statement only
        expectations/oracle | 2 2b90b4f8 | L1 oracle: DropUniqueConstraint [MayBeRefused: removal] -> FOREIGN KEY (unpaired) unnamed
        expectations/oracle | 2 71035e1b | L1 oracle: DropColumn [MayBeRefused: removal] -> FOREIGN KEY (paired) named for another statement only
        expectations/oracle | 2 78aefb63 | L1 oracle: DropColumn [MayBeRefused: removal] -> FOREIGN KEY (paired) unnamed
        expectations/oracle | 4 734bb859 | L1 oracle: DropUniqueConstraint [MayBeRefused: removal] -> UNIQUE (paired) unnamed
        expectations/oracle | 5 9e693810 | L1 oracle: DropUniqueConstraint [MayBeRefused: removal] -> FOREIGN KEY (paired) unnamed
        expectations/oracle | 5 cfbde06c | L1 oracle: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (paired) unnamed
        expectations/oracle | 6 bc7cf15b | L1 oracle: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (unpaired) unnamed
        expectations/oracle | 15 afec53c7 | L1 oracle: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (paired) named for another statement only
        matrix | 1 147187e9 | L1 mysql: DropUniqueConstraint [MayBeRefused: removal] -> FOREIGN KEY (paired) named for another statement only
        matrix | 1 2ef0ad87 | L1 oracle: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (paired) named for another statement only
        matrix | 1 4b9bc8b8 | L1 oracle: DropUniqueConstraint [MayBeRefused: removal] -> UNIQUE (paired) unnamed
        matrix | 1 4de2a5e9 | L1 oracle: DropColumn [MayBeRefused: removal] -> UNIQUE (paired) named for another statement only
        matrix | 1 4ec9acfd | L1 oracle: DropUniqueConstraint [MayBeRefused: removal] -> FOREIGN KEY (unpaired) unnamed
        matrix | 1 5abcaecc | L1 oracle: DropPrimaryKey [MayBeRefused: removal] -> UNIQUE (paired) unnamed
        matrix | 1 6dabe7a2 | L1 oracle: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (unpaired) unnamed
        matrix | 1 7a526c6c | L1 mysql: DropPrimaryKey [MayBeRefused: removal] -> UNIQUE (paired) unnamed
        matrix | 1 ea652ac0 | L1 oracle: DropUniqueConstraint [MayBeRefused: removal] -> FOREIGN KEY (paired) named for another statement only
        matrix | 2 4c8f4f5e | L1 mysql: DropPrimaryKey [MayBeRefused: removal] -> UNIQUE (paired) named for another statement only
        matrix | 2 52488906 | L1 mysql: DropColumn [MayBeRefused: removal] -> UNIQUE (paired) named for another statement only
        matrix | 2 7a7b1977 | L1 oracle: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (paired) unnamed
        matrix | 2 8ff5e322 | L1 oracle: DropUniqueConstraint [MayBeRefused: removal] -> FOREIGN KEY (paired) unnamed
        matrix | 2 a976ee32 | L1 oracle: DropColumn [MayBeRefused: removal] -> FOREIGN KEY (paired) named for another statement only
        matrix | 3 24cf6231 | L1 mysql: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (unpaired) unnamed
        matrix | 3 2f928229 | L1 mysql: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (paired) named for another statement only
        matrix | 3 54f8ecd8 | L1 mysql: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (paired) unnamed
        matrix | 3 cfaf0b46 | L1 mysql: DropColumn [MayBeRefused: removal] -> FOREIGN KEY (paired) named for another statement only
        matrix | 4 1e7a40b5 | L1 oracle: DropColumn [MayBeRefused: removal] -> UNIQUE (paired) unnamed
        matrix | 4 eebb26cb | L1 oracle: DropColumn [MayBeRefused: removal] -> FOREIGN KEY (paired) unnamed
        matrix | 5 9856bccf | L1 oracle: DropColumn [MayBeRefused: removal] -> FOREIGN KEY (unpaired) unnamed
        matrix | 7 1f3d7be8 | L1 mysql: DropUniqueConstraint [MayBeRefused: removal] -> UNIQUE (paired) unnamed
        matrix | 7 b8689f68 | L1 mysql: DropColumn [MayBeRefused: removal] -> FOREIGN KEY (paired) unnamed
        matrix | 7 d28aba35 | L1 mysql: DropColumn [MayBeRefused: removal] -> UNIQUE (paired) unnamed
        matrix | 8 3d3d55fa | L1 mysql: DropUniqueConstraint [MayBeRefused: removal] -> FOREIGN KEY (unpaired) unnamed
        matrix | 9 490c4712 | L1 mysql: DropColumn [MayBeRefused: removal] -> FOREIGN KEY (unpaired) unnamed
        matrix | 11 5a1875fc | L1 mysql: DropUniqueConstraint [MayBeRefused: removal] -> FOREIGN KEY (paired) unnamed
        rows/mysql | 2 62f0a76a | L1 mysql: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (paired) named by its own warning only
        rows/mysql | 2 62f0a76a | L1 mysql: DropUniqueConstraint [MayBeRefused: removal] -> FOREIGN KEY (paired) named by its own warning only
        rows/mysql | 4 a11065ad | L1 mysql: DropUniqueConstraint [MayBeRefused: removal] -> FOREIGN KEY (paired) unnamed
        rows/mysql | 4 ed16812f | L1 mysql: DropUniqueConstraint [MayBeRefused: removal] -> UNIQUE (paired) named for another statement only
        rows/mysql | 10 50bc2a4b | L1 mysql: DropPrimaryKey [MayBeRefused: removal] -> UNIQUE (paired) named for another statement only
        rows/mysql | 13 aede282b | L1 mysql: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (paired) unnamed
        rows/mysql | 13 f4b30b9c | L1 mysql: DropUniqueConstraint [MayBeRefused: removal] -> FOREIGN KEY (paired) named for another statement only
        rows/mysql | 43 482b1183 | L1 mysql: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (paired) named for another statement only
        rows/oracle | 2 9102aef7 | L1 oracle: DropUniqueConstraint [MayBeRefused: removal] -> FOREIGN KEY (paired) unnamed
        rows/oracle | 4 81a78ed2 | L1 oracle: DropPrimaryKey [MayBeRefused: removal] -> UNIQUE (paired) named for another statement only
        rows/oracle | 6 464c682e | L1 oracle: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (paired) unnamed
        rows/oracle | 7 70722e83 | L1 oracle: DropUniqueConstraint [MayBeRefused: removal] -> FOREIGN KEY (paired) named for another statement only
        rows/oracle | 50 3cac6d2b | L1 oracle: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (paired) named for another statement only
        seeds/mysql | 1 ef689ce8 | L1 mysql: DropColumn [MayBeRefused: removal] -> FOREIGN KEY (unpaired) named by its own warning only
        seeds/mysql | 1 ef689ce8 | L1 mysql: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (unpaired) named by its own warning only
        seeds/mysql | 1 ef689ce8 | L1 mysql: DropUniqueConstraint [MayBeRefused: removal] -> FOREIGN KEY (unpaired) named by its own warning only
        seeds/mysql | 7 edfdcdfa | L1 mysql: DropUniqueConstraint [MayBeRefused: removal] -> FOREIGN KEY (paired) named by its own warning only
        seeds/mysql | 9 4f24336b | L1 mysql: DropColumn [MayBeRefused: removal] -> FOREIGN KEY (paired) unnamed
        seeds/mysql | 9 a06312d1 | L1 mysql: DropColumn [MayBeRefused: removal] -> FOREIGN KEY (paired) named by its own warning only
        seeds/mysql | 13 b420b140 | L1 mysql: DropPrimaryKey [MayBeRefused: removal] -> PRIMARY KEY (paired) unnamed
        seeds/mysql | 17 f5ed9d34 | L1 mysql: DropColumn [MayBeRefused: removal] -> UNIQUE (paired) unnamed
        seeds/mysql | 21 e8ed7057 | L1 mysql: DropPrimaryKey [MayBeRefused: removal] -> UNIQUE (paired) unnamed
        seeds/mysql | 27 895ec1ae | L1 mysql: DropUniqueConstraint [MayBeRefused: removal] -> UNIQUE (paired) unnamed
        seeds/mysql | 31 67bd7aca | L1 mysql: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (paired) unnamed
        seeds/mysql | 38 ebbff6c5 | L1 mysql: DropUniqueConstraint [MayBeRefused: removal] -> FOREIGN KEY (paired) unnamed
        seeds/mysql | 40 482efab1 | L1 mysql: DropColumn [MayBeRefused: removal] -> FOREIGN KEY (unpaired) unnamed
        seeds/mysql | 50 de312d82 | L1 mysql: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (unpaired) unnamed
        seeds/mysql | 55 ea700452 | L1 mysql: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (paired) named by its own warning only
        seeds/mysql | 65 ab776404 | L1 mysql: DropColumn [MayBeRefused: removal] -> UNIQUE (paired) named for another statement only
        seeds/mysql | 70 04cf7757 | L1 mysql: DropUniqueConstraint [MayBeRefused: removal] -> FOREIGN KEY (unpaired) unnamed
        seeds/mysql | 76 f1627d05 | L1 mysql: DropUniqueConstraint [MayBeRefused: removal] -> UNIQUE (paired) named for another statement only
        seeds/mysql | 92 0fa20a30 | L1 mysql: DropPrimaryKey [MayBeRefused: removal] -> PRIMARY KEY (paired) named for another statement only
        seeds/mysql | 114 73141981 | L1 mysql: DropPrimaryKey [MayBeRefused: removal] -> UNIQUE (paired) named for another statement only
        seeds/mysql | 147 5f8a41b0 | L1 mysql: DropColumn [MayBeRefused: removal] -> FOREIGN KEY (paired) named for another statement only
        seeds/mysql | 264 d7ed95bf | L1 mysql: DropUniqueConstraint [MayBeRefused: removal] -> FOREIGN KEY (paired) named for another statement only
        seeds/mysql | 324 50179d9d | L1 mysql: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (paired) named for another statement only
        seeds/oracle | 1 c3938f1b | L1 oracle: DropColumn [MayBeRefused: removal] -> FOREIGN KEY (unpaired) named by its own warning only
        seeds/oracle | 2 aa5d29c7 | L1 oracle: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (unpaired) named by its own warning only
        seeds/oracle | 4 5e3381ef | L1 oracle: DropUniqueConstraint [MayBeRefused: removal] -> UNIQUE (paired) unnamed
        seeds/oracle | 6 cab63c39 | L1 oracle: DropColumn [MayBeRefused: removal] -> UNIQUE (paired) unnamed
        seeds/oracle | 6 f31609b4 | L1 oracle: DropPrimaryKey [MayBeRefused: removal] -> UNIQUE (paired) unnamed
        seeds/oracle | 12 86a5cf40 | L1 oracle: DropColumn [MayBeRefused: removal] -> FOREIGN KEY (paired) named by its own warning only
        seeds/oracle | 13 61a3f08b | L1 oracle: DropColumn [MayBeRefused: removal] -> FOREIGN KEY (paired) unnamed
        seeds/oracle | 16 679721eb | L1 oracle: DropPrimaryKey [MayBeRefused: removal] -> PRIMARY KEY (paired) unnamed
        seeds/oracle | 17 7d49b01a | L1 oracle: DropUniqueConstraint [MayBeRefused: removal] -> FOREIGN KEY (paired) named by its own warning only
        seeds/oracle | 20 4b1f5f07 | L1 oracle: DropColumn [MayBeRefused: removal] -> UNIQUE (paired) named for another statement only
        seeds/oracle | 20 5b05edce | L1 oracle: DropUniqueConstraint [MayBeRefused: removal] -> FOREIGN KEY (paired) unnamed
        seeds/oracle | 20 d76d1b07 | L1 oracle: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (paired) unnamed
        seeds/oracle | 22 e6197ac6 | L1 oracle: DropUniqueConstraint [MayBeRefused: removal] -> UNIQUE (paired) named for another statement only
        seeds/oracle | 28 b68e36d2 | L1 oracle: DropColumn [MayBeRefused: removal] -> FOREIGN KEY (unpaired) unnamed
        seeds/oracle | 44 55aaa2f7 | L1 oracle: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (unpaired) unnamed
        seeds/oracle | 52 ffef2ba4 | L1 oracle: DropUniqueConstraint [MayBeRefused: removal] -> FOREIGN KEY (unpaired) unnamed
        seeds/oracle | 61 262ab3c0 | L1 oracle: DropPrimaryKey [MayBeRefused: removal] -> UNIQUE (paired) named for another statement only
        seeds/oracle | 80 5f4b1d45 | L1 oracle: DropColumn [MayBeRefused: removal] -> FOREIGN KEY (paired) named for another statement only
        seeds/oracle | 81 f1f29a47 | L1 oracle: DropPrimaryKey [MayBeRefused: removal] -> PRIMARY KEY (paired) named for another statement only
        seeds/oracle | 85 c0134205 | L1 oracle: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (paired) named by its own warning only
        seeds/oracle | 158 fab4db83 | L1 oracle: DropUniqueConstraint [MayBeRefused: removal] -> FOREIGN KEY (paired) named for another statement only
        seeds/oracle | 260 c6a409f0 | L1 oracle: DropPrimaryKey [MayBeRefused: removal] -> FOREIGN KEY (paired) named for another statement only
        # LG2 @ round2-second-fixes
        seeds/mysql | nightly | L1 mysql: AlterColumn [MayBeRefused: padding-in-key] -> FOREIGN KEY (unpaired) unnamed
        seeds/oracle | nightly | L1 oracle: AlterColumn [MayBeRefused: value-does-not-fit] -> FOREIGN KEY (unpaired) unnamed
        expectations/mysql | 2 f8ba4c7b | L1 mysql: AddPrimaryKey [MayBeRefused: new-key] -> FOREIGN KEY (unpaired) unnamed
        expectations/mysql | 2 fbd58936 | L1 mysql: AddForeignKey [Refused: set-null-on-not-null] -> FOREIGN KEY (unpaired) unnamed
        expectations/mysql | 4 889b53b6 | L1 mysql: AddForeignKey [MayBeRefused: no-candidate-key] -> FOREIGN KEY (unpaired) unnamed
        expectations/mysql | 6 f1c94064 | L1 mysql: AddForeignKey [MayBeRefused: foreign-key-types] -> FOREIGN KEY (unpaired) unnamed
        expectations/mysql | 8 74d63bdf | L1 mysql: AddForeignKey [Refused: index-name-taken] -> FOREIGN KEY (unpaired) unnamed
        expectations/mysql | 14 dd2832a5 | L1 mysql: AddUniqueConstraint [MayBeRefused: new-key] -> FOREIGN KEY (unpaired) unnamed
        expectations/oracle | 2 f8ba4c7b | L1 oracle: AddPrimaryKey [MayBeRefused: new-key] -> FOREIGN KEY (unpaired) unnamed
        expectations/oracle | 4 889b53b6 | L1 oracle: AddForeignKey [MayBeRefused: no-candidate-key] -> FOREIGN KEY (unpaired) unnamed
        expectations/oracle | 6 f1c94064 | L1 oracle: AddForeignKey [MayBeRefused: foreign-key-types] -> FOREIGN KEY (unpaired) unnamed
        expectations/oracle | 6 f1c94064 | L1 oracle: AlterColumn [Unmeasured: type-spelling] -> FOREIGN KEY (unpaired) unnamed
        expectations/oracle | 12 f2077bf8 | L1 oracle: AddUniqueConstraint [MayBeRefused: new-key] -> FOREIGN KEY (unpaired) unnamed
        matrix | 1 2435d1ed | L1 mysql: AddForeignKey [MayBeRefused: row-copy] -> FOREIGN KEY (unpaired) unnamed
        matrix | 1 447a4118 | L1 oracle: AddUniqueConstraint [MayBeRefused: new-key] -> FOREIGN KEY (unpaired) unnamed
        matrix | 1 53bcf643 | L1 oracle: AddPrimaryKey [MayBeRefused: new-key] -> FOREIGN KEY (unpaired) unnamed
        matrix | 1 70bb5f01 | L1 oracle: AddColumn [MayBeRefused: not-null-column] -> FOREIGN KEY (unpaired) unnamed
        matrix | 1 92f7b569 | L1 mysql: AddPrimaryKey [MayBeRefused: new-key] -> FOREIGN KEY (unpaired) unnamed
        matrix | 1 e86b945a | L1 mysql: AddUniqueConstraint [MayBeRefused: new-key] -> FOREIGN KEY (unpaired) unnamed
        matrix | 1 f5b80124 | L1 oracle: AlterColumn [Refused: computed-column] -> FOREIGN KEY (unpaired) unnamed
        seeds/mysql | 1 9cd129f8 | L1 mysql: AlterColumn [MayBeRefused: value-does-not-fit] -> FOREIGN KEY (unpaired) unnamed
        seeds/mysql | 1 ab79acbd | L1 mysql: AlterColumn [MayBeRefused: narrowed-digits] -> FOREIGN KEY (unpaired) unnamed
        seeds/mysql | 3 b50f6779 | L1 mysql: AlterColumn [MayBeRefused: row-copy] -> FOREIGN KEY (unpaired) unnamed
        seeds/mysql | 4 31d8113b | L1 mysql: AddForeignKey [MayBeRefused: no-candidate-key] -> FOREIGN KEY (unpaired) unnamed
        seeds/mysql | 4 c5b58e74 | L1 mysql: AlterColumn [Unmeasured: type-spelling] -> FOREIGN KEY (unpaired) unnamed
        seeds/mysql | 9 757ef995 | L1 mysql: AlterColumn [MayBeRefused: narrowed-length] -> FOREIGN KEY (unpaired) unnamed
        seeds/mysql | 11 1da67989 | L1 mysql: AddForeignKey [MayBeRefused: row-copy] -> FOREIGN KEY (unpaired) unnamed
        seeds/mysql | 14 542c795e | L1 mysql: AddForeignKey [MayBeRefused: new-foreign-key] -> FOREIGN KEY (unpaired) unnamed
        seeds/mysql | 15 c7f84ef8 | L1 mysql: AddForeignKey [Refused: set-null-on-not-null] -> FOREIGN KEY (unpaired) unnamed
        seeds/mysql | 22 8711332d | L1 mysql: AddForeignKey [Refused: index-name-taken] -> FOREIGN KEY (unpaired) unnamed
        seeds/mysql | 42 e4cc539d | L1 mysql: AddForeignKey [MayBeRefused: foreign-key-types] -> FOREIGN KEY (unpaired) unnamed
        seeds/mysql | 43 0dfc2091 | L1 mysql: AddPrimaryKey [MayBeRefused: new-key] -> FOREIGN KEY (unpaired) unnamed
        seeds/mysql | 57 c6a012b6 | L1 mysql: AddUniqueConstraint [MayBeRefused: new-key] -> FOREIGN KEY (unpaired) unnamed
        seeds/oracle | 1 2289b221 | L1 oracle: AddPrimaryKey [MayBeRefused: nullable-key-column] -> FOREIGN KEY (unpaired) unnamed
        seeds/oracle | 1 bba155c5 | L1 oracle: AddForeignKey [MayBeRefused: no-candidate-key] -> FOREIGN KEY (unpaired) unnamed
        seeds/oracle | 2 66746276 | L1 oracle: AlterColumn [MayBeRefused: narrowed-digits] -> FOREIGN KEY (unpaired) unnamed
        seeds/oracle | 2 f9f514b7 | L1 oracle: AlterColumn [Unmeasured: type-spelling] -> FOREIGN KEY (unpaired) unnamed
        seeds/oracle | 7 244a553a | L1 oracle: AlterColumn [MayBeRefused: narrowed-length] -> FOREIGN KEY (unpaired) unnamed
        seeds/oracle | 10 e9990b08 | L1 oracle: AddColumn [MayBeRefused: not-null-column] -> FOREIGN KEY (unpaired) unnamed
        seeds/oracle | 21 ab652dcd | L1 oracle: AddPrimaryKey [MayBeRefused: new-key] -> FOREIGN KEY (unpaired) unnamed
        seeds/oracle | 24 a034ed20 | L1 oracle: AddForeignKey [MayBeRefused: new-foreign-key] -> FOREIGN KEY (unpaired) unnamed
        seeds/oracle | 56 ecdf763b | L1 oracle: AddUniqueConstraint [MayBeRefused: new-key] -> FOREIGN KEY (unpaired) unnamed
        # LG3 @ round2-second-fixes
        seeds/mysql | nightly | L1 mysql: AddForeignKey [MayBeRefused: new-foreign-key] -> FOREIGN KEY (unpaired) named by its own warning only
        seeds/mysql | nightly | L1 mysql: AddPrimaryKey [MayBeRefused: new-key] -> FOREIGN KEY (unpaired) named by its own warning only
        seeds/oracle | nightly | L1 oracle: AlterColumn [MayBeRefused: not-null] -> FOREIGN KEY (unpaired) named by its own warning only
        seeds/mysql | 1 ef689ce8 | L1 mysql: AlterColumn [MayBeRefused: not-null] -> FOREIGN KEY (unpaired) named by its own warning only
        seeds/mysql | 2 228af1d3 | L1 mysql: AddForeignKey [MayBeRefused: new-foreign-key] -> FOREIGN KEY (paired) named by its own warning only
        seeds/mysql | 15 80e343f9 | L1 mysql: AddForeignKey [MayBeRefused: no-candidate-key] -> FOREIGN KEY (paired) named by its own warning only
        seeds/oracle | 1 6195df46 | L1 oracle: AlterColumn [Unmeasured: type-spelling] -> FOREIGN KEY (unpaired) named by its own warning only
        seeds/oracle | 1 c3938f1b | L1 oracle: AddColumn [MayBeRefused: not-null-column] -> FOREIGN KEY (unpaired) named by its own warning only
        seeds/oracle | 1 c3938f1b | L1 oracle: AddPrimaryKey [MayBeRefused: new-key] -> FOREIGN KEY (unpaired) named by its own warning only
        seeds/oracle | 5 92ba427d | L1 oracle: AddForeignKey [MayBeRefused: new-foreign-key] -> FOREIGN KEY (paired) named by its own warning only
        seeds/oracle | 33 b84b01ad | L1 oracle: AddForeignKey [MayBeRefused: no-candidate-key] -> FOREIGN KEY (paired) named by its own warning only
        # LG4 @ round2-second-fixes
        expectations/oracle | 1 c929beb3 | L1 oracle: AddForeignKey [MayBeRefused: foreign-key-types] -> FOREIGN KEY (paired) named for another statement only
        rows/mysql | 1 02262d2f | L1 mysql: AddForeignKey [MayBeRefused: new-foreign-key] -> FOREIGN KEY (paired) named for another statement only
        rows/mysql | 6 c1a4b67f | L1 mysql: AddForeignKey [MayBeRefused: no-candidate-key] -> FOREIGN KEY (paired) named for another statement only
        rows/oracle | 25 b150c609 | L1 oracle: AddForeignKey [MayBeRefused: no-candidate-key] -> FOREIGN KEY (paired) named for another statement only
        seeds/mysql | 21 74810407 | L1 mysql: AddForeignKey [MayBeRefused: new-foreign-key] -> FOREIGN KEY (paired) named for another statement only
        seeds/mysql | 88 06482806 | L1 mysql: AddForeignKey [MayBeRefused: no-candidate-key] -> FOREIGN KEY (paired) named for another statement only
        seeds/oracle | 22 34c4eeaf | L1 oracle: AddForeignKey [MayBeRefused: new-foreign-key] -> FOREIGN KEY (paired) named for another statement only
        seeds/oracle | 55 595d9197 | L1 oracle: AddForeignKey [MayBeRefused: no-candidate-key] -> FOREIGN KEY (paired) named for another statement only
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
