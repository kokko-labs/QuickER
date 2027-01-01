using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Provider.Sync.Steps;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

internal static partial class SyncPassingStatements
{
    /// <summary>外部キーを外す文が 2 本目から流す DDL の種類の名前</summary>
    public const string AfterDropForeignKey = "DropForeignKey/2";

    /// <summary>答えの鍵を見た所：行列と型の綴りの総当たり</summary>
    public const string SeenInMatrix = "行列";

    /// <summary>答えの全部（<c>方言 | 文の種類 | 答え | 理由の名前 | 見た所</c>）</summary>
    /// <remarks>
    /// 見た所は、行列＝行列と型の綴りの総当たり、網＝能力の組の網（期待の行と種）、読み＝<see cref="SyncStatementRows"/> の行だけ。
    /// 答えを作る所が、ここに無い組を断る。全部の組に、文だけを流す行が 1 つ以上在る（<see cref="SyncStatementRows"/>）。
    /// </remarks>
    private const string AnswerTable = """
        mysql | AddColumn | MayBeRefused | length-limit | 網
        mysql | AddColumn | MayBeRefused | not-null-column-type | 読み
        mysql | AddColumn | Passes | add-not-null-column | 行列
        mysql | AddColumn | Passes | add-nullable-column | 行列
        mysql | AddColumn | Refused | members-differ-only-by-case | 行列
        mysql | AddColumn | Refused | row-size | 行列
        mysql | AddColumn | Refused | type-over-limit | 行列
        mysql | AddColumn | Refused | unknown-type | 行列
        mysql | AddColumn | Refused | unusable-date-default | 行列
        mysql | AddForeignKey | MayBeRefused | foreign-key-types | 読み
        mysql | AddForeignKey | MayBeRefused | new-foreign-key | 行列
        mysql | AddForeignKey | MayBeRefused | no-candidate-key | 網
        mysql | AddForeignKey | MayBeRefused | row-copy | 行列
        mysql | AddForeignKey | Passes | live-foreign-key | 行列
        mysql | AddForeignKey | Passes | new-foreign-key-without-rows | 読み
        mysql | AddForeignKey | Refused | index-name-taken | 行列
        mysql | AddForeignKey | Refused | set-null-on-not-null | 読み
        mysql | AddForeignKey | Refused | unusable-date-default | 行列
        mysql | AddPrimaryKey | MayBeRefused | key-column-count | 読み
        mysql | AddPrimaryKey | MayBeRefused | length-limit | 網
        mysql | AddPrimaryKey | MayBeRefused | new-key | 行列
        mysql | AddPrimaryKey | MayBeRefused | nullable-key-column | 読み
        mysql | AddPrimaryKey | MayBeRefused | padding-in-key | 読み
        mysql | AddPrimaryKey | Passes | key-over-live-key | 行列
        mysql | AddPrimaryKey | Passes | key-over-live-key-beside-dates | 行列
        mysql | AddPrimaryKey | Refused | unindexable-type | 読み
        mysql | AddPrimaryKey | Refused | unusable-date-default | 読み
        mysql | AddUniqueConstraint | MayBeRefused | key-column-count | 読み
        mysql | AddUniqueConstraint | MayBeRefused | length-limit | 網
        mysql | AddUniqueConstraint | MayBeRefused | new-key | 行列
        mysql | AddUniqueConstraint | MayBeRefused | padding-in-key | 読み
        mysql | AddUniqueConstraint | Passes | key-over-live-key | 行列
        mysql | AddUniqueConstraint | Passes | key-over-live-key-beside-dates | 行列
        mysql | AddUniqueConstraint | Refused | unindexable-type | 読み
        mysql | AddUniqueConstraint | Refused | unusable-date-default | 行列
        mysql | AlterColumn | MayBeRefused | computed-column | 読み
        mysql | AlterColumn | MayBeRefused | length-limit | 網
        mysql | AlterColumn | MayBeRefused | multi-column-check | 読み
        mysql | AlterColumn | MayBeRefused | narrowed-digits | 行列
        mysql | AlterColumn | MayBeRefused | narrowed-length | 行列
        mysql | AlterColumn | MayBeRefused | not-null | 行列
        mysql | AlterColumn | MayBeRefused | padding-in-key | 行列
        mysql | AlterColumn | MayBeRefused | row-copy | 網
        mysql | AlterColumn | MayBeRefused | single-column-check | 読み
        mysql | AlterColumn | MayBeRefused | value-does-not-fit | 行列
        mysql | AlterColumn | Passes | allow-null | 網
        mysql | AlterColumn | Passes | allow-null-beside-dates | 網
        mysql | AlterColumn | Passes | longer-text-beside-dates | 読み
        mysql | AlterColumn | Passes | measured-type-change | 行列
        mysql | AlterColumn | Passes | measured-type-change-beside-new-dates | 網
        mysql | AlterColumn | Passes | same-type | 読み
        mysql | AlterColumn | Passes | same-type-beside-dates | 読み
        mysql | AlterColumn | Refused | inbound-foreign-key | 行列
        mysql | AlterColumn | Refused | kept-foreign-key | 行列
        mysql | AlterColumn | Refused | members-differ-only-by-case | 行列
        mysql | AlterColumn | Refused | outside-foreign-key | 行列
        mysql | AlterColumn | Refused | type-over-limit | 行列
        mysql | AlterColumn | Refused | unknown-type | 行列
        mysql | AlterColumn | Refused | unindexable-type | 行列
        mysql | AlterColumn | Refused | unusable-date-default | 行列
        mysql | CreateTable | MayBeRefused | length-limit | 網
        mysql | CreateTable | Passes | create-table | 行列
        mysql | CreateTable | Refused | members-differ-only-by-case | 行列
        mysql | CreateTable | Refused | object-name-taken | 行列
        mysql | CreateTable | Refused | type-over-limit | 行列
        mysql | CreateTable | Refused | unknown-type | 行列
        mysql | DropColumn | MayBeRefused | removal | 行列
        mysql | DropColumn | Refused | computed-column | 読み
        mysql | DropColumn | Refused | inbound-foreign-key | 読み
        mysql | DropColumn | Refused | multi-column-check | 行列
        mysql | DropColumn | Refused | outside-foreign-key | 行列
        mysql | DropColumn | Refused | unusable-date-default | 行列
        mysql | DropForeignKey | Passes | drop-foreign-key | 行列
        mysql | DropForeignKey | Refused | unusable-date-default | 行列
        mysql | DropForeignKey/2 | Passes | foreign-key-index-cleanup | 行列
        mysql | DropForeignKey/2 | Refused | auto-increment-loses-index | 行列
        mysql | DropPrimaryKey | MayBeRefused | removal | 行列
        mysql | DropPrimaryKey | Passes | no-primary-key | 行列
        mysql | DropPrimaryKey | Refused | inbound-foreign-key | 行列
        mysql | DropPrimaryKey | Refused | supports-foreign-key | 網
        mysql | DropPrimaryKey | Refused | unusable-date-default | 行列
        mysql | DropTable | Passes | drop-table | 行列
        mysql | DropTable | Refused | inbound-foreign-key | 行列
        mysql | DropTable | Refused | referenced-table | 読み
        mysql | DropUniqueConstraint | MayBeRefused | removal | 行列
        mysql | DropUniqueConstraint | Refused | auto-increment-loses-index | 読み
        mysql | DropUniqueConstraint | Refused | inbound-foreign-key | 行列
        mysql | DropUniqueConstraint | Refused | supports-foreign-key | 行列
        mysql | DropUniqueConstraint | Refused | unusable-date-default | 行列
        mysql | MoveColumn | Passes | move-column | 行列
        mysql | MoveColumn | Passes | move-column-beside-dates | 網
        mysql | MoveColumn | Refused | unusable-date-default | 行列
        mysql | SetColumnDescription | Passes | column-description | 行列
        mysql | SetColumnDescription | Passes | column-description-beside-dates | 網
        mysql | SetColumnDescription | Refused | unusable-date-default | 行列
        mysql | SetTableDescription | Passes | table-description | 網
        mysql | SetTableDescription | Refused | unusable-date-default | 読み
        oracle | AddColumn | MayBeRefused | not-null-column | 行列
        oracle | AddColumn | Passes | add-nullable-column | 行列
        oracle | AddColumn | Refused | type-over-limit | 行列
        oracle | AddColumn | Refused | unknown-type | 行列
        oracle | AddForeignKey | MayBeRefused | foreign-key-types | 読み
        oracle | AddForeignKey | MayBeRefused | new-foreign-key | 行列
        oracle | AddForeignKey | MayBeRefused | no-candidate-key | 網
        oracle | AddForeignKey | Passes | live-foreign-key | 行列
        oracle | AddForeignKey | Passes | new-foreign-key-without-rows | 読み
        oracle | AddPrimaryKey | MayBeRefused | key-column-count | 読み
        oracle | AddPrimaryKey | MayBeRefused | length-limit | 読み
        oracle | AddPrimaryKey | MayBeRefused | new-key | 行列
        oracle | AddPrimaryKey | MayBeRefused | nullable-key-column | 網
        oracle | AddPrimaryKey | MayBeRefused | padding-in-key | 読み
        oracle | AddPrimaryKey | Passes | key-over-live-key | 行列
        oracle | AddPrimaryKey | Refused | unindexable-type | 読み
        oracle | AddUniqueConstraint | MayBeRefused | key-column-count | 読み
        oracle | AddUniqueConstraint | MayBeRefused | length-limit | 読み
        oracle | AddUniqueConstraint | MayBeRefused | new-key | 行列
        oracle | AddUniqueConstraint | MayBeRefused | padding-in-key | 読み
        oracle | AddUniqueConstraint | Passes | key-over-live-key | 行列
        oracle | AddUniqueConstraint | Refused | unindexable-type | 読み
        oracle | AlterColumn | MayBeRefused | length-limit | 読み
        oracle | AlterColumn | MayBeRefused | narrowed-digits | 行列
        oracle | AlterColumn | MayBeRefused | narrowed-length | 行列
        oracle | AlterColumn | MayBeRefused | not-null | 行列
        oracle | AlterColumn | MayBeRefused | padding-in-key | 行列
        oracle | AlterColumn | MayBeRefused | value-does-not-fit | 行列
        oracle | AlterColumn | Passes | allow-null | 網
        oracle | AlterColumn | Passes | measured-type-change | 行列
        oracle | AlterColumn | Passes | same-type | 読み
        oracle | AlterColumn | Refused | computed-column | 行列
        oracle | AlterColumn | Refused | inbound-foreign-key | 読み
        oracle | AlterColumn | Refused | kept-foreign-key | 行列
        oracle | AlterColumn | Refused | multi-column-check | 読み
        oracle | AlterColumn | Refused | outside-foreign-key | 読み
        oracle | AlterColumn | Refused | single-column-check | 読み
        oracle | AlterColumn | Refused | type-over-limit | 行列
        oracle | AlterColumn | Refused | unknown-type | 行列
        oracle | AlterColumn | Refused | unindexable-type | 行列
        oracle | AlterColumn | Unmeasured | type-spelling | 行列
        oracle | CreateTable | Passes | create-table | 行列
        oracle | CreateTable | Refused | object-name-taken | 行列
        oracle | CreateTable | Refused | type-over-limit | 行列
        oracle | CreateTable | Refused | unknown-type | 行列
        oracle | CreateTable | Refused | unreported-object-name-taken | 行列
        oracle | DropColumn | MayBeRefused | removal | 行列
        oracle | DropColumn | Refused | computed-column | 読み
        oracle | DropColumn | Refused | inbound-foreign-key | 読み
        oracle | DropColumn | Refused | multi-column-check | 行列
        oracle | DropColumn | Refused | outside-foreign-key | 読み
        oracle | DropForeignKey | Passes | drop-foreign-key | 行列
        oracle | DropPrimaryKey | MayBeRefused | removal | 行列
        oracle | DropPrimaryKey | Passes | no-primary-key | 行列
        oracle | DropPrimaryKey | Refused | inbound-foreign-key | 行列
        oracle | DropPrimaryKey | Refused | referenced-key | 網
        oracle | DropTable | Passes | drop-table | 行列
        oracle | DropTable | Refused | inbound-foreign-key | 行列
        oracle | DropTable | Refused | referenced-table | 読み
        oracle | DropUniqueConstraint | MayBeRefused | removal | 行列
        oracle | DropUniqueConstraint | Refused | inbound-foreign-key | 行列
        oracle | DropUniqueConstraint | Refused | referenced-key | 行列
        oracle | SetColumnDescription | Passes | column-description | 行列
        oracle | SetTableDescription | Passes | table-description | 網
        """;

    /// <summary>
    /// 実 DB で流して分かった答え（<c>行の Id | committed か、エラーの文に含まれる番号か文</c>。流していない行は載せない）
    /// </summary>
    /// <remarks>
    /// Oracle は番号だけを書く（文は DB の言語で変わる）。MySQL の実行器のエラーの文は番号を持たないので、DB の文を書く。
    /// </remarks>
    private const string MeasuredTable = """
        mysql/add-column | committed
        mysql/add-column-beside-date-default | Invalid default value for 'd'
        mysql/add-column-beside-dates | committed
        mysql/add-column-case-twins | Column 'n' has duplicated value 'b' in ENUM
        mysql/add-column-long-row | Row size too large
        mysql/add-column-not-null | Invalid use of NULL value
        mysql/add-column-not-null-bigint | committed
        mysql/add-column-not-null-bit | committed
        mysql/add-column-not-null-blob | committed
        mysql/add-column-not-null-char | committed
        mysql/add-column-not-null-date | Incorrect date value: '0000-00-00' for column 'n' at row 1
        mysql/add-column-not-null-datetime | Incorrect datetime value: '0000-00-00 00:00:00' for column 'n' at row 1
        mysql/add-column-not-null-decimal | committed
        mysql/add-column-not-null-double | committed
        mysql/add-column-not-null-enum | committed
        mysql/add-column-not-null-float | committed
        mysql/add-column-not-null-geometry | Invalid use of NULL value
        mysql/add-column-not-null-int | committed
        mysql/add-column-not-null-json | committed
        mysql/add-column-not-null-longblob | committed
        mysql/add-column-not-null-longtext | committed
        mysql/add-column-not-null-measured | committed
        mysql/add-column-not-null-mediumblob | committed
        mysql/add-column-not-null-mediumint | committed
        mysql/add-column-not-null-mediumtext | committed
        mysql/add-column-not-null-point | Invalid use of NULL value
        mysql/add-column-not-null-set | committed
        mysql/add-column-not-null-smallint | committed
        mysql/add-column-not-null-text | committed
        mysql/add-column-not-null-tinyblob | committed
        mysql/add-column-not-null-tinyint | committed
        mysql/add-column-not-null-tinytext | committed
        mysql/add-column-not-null-varbinary | committed
        mysql/add-column-not-null-year | committed
        mysql/add-column-row-size | Row size too large
        mysql/add-column-type-over-limit | Column length too big for column 'n' (max = 255); use BLOB or TEXT instead
        mysql/add-column-unknown-type | You have an error in your SQL syntax
        mysql/add-foreign-key-again | committed
        mysql/add-foreign-key-again-beside-date-default | Invalid default value for 'd'
        mysql/add-foreign-key-beside-dates | Incorrect date value: '0000-00-00' for column 'd' at row 1
        mysql/add-foreign-key-beside-new-dates | committed
        mysql/add-foreign-key-index-name-taken | Duplicate key name 'fk_u'
        mysql/add-foreign-key-on-new-column | committed
        mysql/add-foreign-key-on-new-column-beside-dates | Incorrect date value: '0000-00-00' for column 'd' at row 1
        mysql/add-foreign-key-on-new-table | committed
        mysql/add-foreign-key-orphan | Cannot add or update a child row: a foreign key constraint fails
        mysql/add-foreign-key-other-type | Referencing column 's' and referenced column 'id' in foreign key constraint 'fk_t' are incompatible.
        mysql/add-foreign-key-set-null | Column 'pid' cannot be NOT NULL: needed in a foreign key constraint 'fk_n' SET NULL
        mysql/add-foreign-key-without-key | Failed to add the foreign key constraint. Missing unique key for constraint 'fk_v' in the referenced table 'p'
        mysql/add-primary-key-again | committed
        mysql/add-primary-key-again-beside-dates | committed
        mysql/add-primary-key-again-over-unindexable | BLOB/TEXT column 'v' used in key specification without a key length
        mysql/add-primary-key-beside-date-default | Invalid default value for 'd'
        mysql/add-primary-key-duplicates | Duplicate entry '1' for key 't.PRIMARY'
        mysql/add-primary-key-long | Specified key was too long; max key length is 3072 bytes
        mysql/add-primary-key-many-columns | Too many key parts specified; max 16 parts allowed
        mysql/add-primary-key-over-unique-made-not-null | committed
        mysql/add-primary-key-over-null | Invalid use of NULL value
        mysql/add-primary-key-padding | Duplicate entry 'a' for key 't.PRIMARY'
        mysql/add-unique-again | committed
        mysql/add-unique-again-beside-dates | committed
        mysql/add-unique-again-over-unindexable | BLOB/TEXT column 'v' used in key specification without a key length
        mysql/add-unique-beside-date-default | Invalid default value for 'd'
        mysql/add-unique-duplicates | Duplicate entry '1' for key 't.uq_t'
        mysql/add-unique-long | Specified key was too long; max key length is 3072 bytes
        mysql/add-unique-many-columns | Too many key parts specified; max 16 parts allowed
        mysql/add-unique-over-nullable-unique | committed
        mysql/add-unique-over-unique-made-not-null | committed
        mysql/add-unique-padding | Duplicate entry 'a' for key 't.uq_t'
        mysql/alter-allow-null | committed
        mysql/alter-allow-null-beside-date-default | Invalid default value for 'd'
        mysql/alter-allow-null-beside-dates | committed
        mysql/alter-allow-null-computed-column | committed
        mysql/alter-case-twins | Column 'v' has duplicated value 'b' in ENUM
        mysql/alter-computed-column | committed
        mysql/alter-enum-computed-column | Truncated incorrect DOUBLE value: 'a'
        mysql/alter-enum-multi-column-check | Check constraint 'ck_h' is violated.
        mysql/alter-enum-single-column-check | Check constraint 'ck_h' is violated.
        mysql/alter-foreign-key-child | Referencing column 'pid' and referenced column 'id' in foreign key constraint 'fk_c' are incompatible.
        mysql/alter-foreign-key-child-char-to-varchar | Cannot change column 'v': used in a foreign key constraint
        mysql/alter-foreign-key-child-longer-binary | Cannot change column 'v': used in a foreign key constraint
        mysql/alter-foreign-key-child-longer-bytes | committed
        mysql/alter-foreign-key-child-longer-bytes-over-255-bytes | Cannot change column 'v': used in a foreign key constraint
        mysql/alter-foreign-key-child-longer-char | Cannot change column 'v': used in a foreign key constraint
        mysql/alter-foreign-key-child-longer-text | committed
        mysql/alter-foreign-key-child-longer-text-above-255-bytes | committed
        mysql/alter-foreign-key-child-longer-text-over-255-bytes | Cannot change column 'v': used in a foreign key constraint
        mysql/alter-foreign-key-child-varchar-to-char | Cannot change column 'v': used in a foreign key constraint
        mysql/alter-foreign-key-parent | Referencing column 'pid' and referenced column 'id' in foreign key constraint 'fk_c' are incompatible.
        mysql/alter-inbound | Referencing column 'x' and referenced column 'a' in foreign key constraint 'fk_in' are incompatible.
        mysql/alter-inbound-char-to-varchar | Cannot change column 'v': used in a foreign key constraint
        mysql/alter-inbound-longer-binary | Cannot change column 'v': used in a foreign key constraint
        mysql/alter-inbound-longer-bytes | committed
        mysql/alter-inbound-longer-bytes-over-255-bytes | Cannot change column 'v': used in a foreign key constraint
        mysql/alter-inbound-longer-char | Cannot change column 'v': used in a foreign key constraint
        mysql/alter-inbound-longer-text | committed
        mysql/alter-inbound-longer-text-above-255-bytes | committed
        mysql/alter-inbound-longer-text-over-255-bytes | Cannot change column 'v': used in a foreign key constraint
        mysql/alter-inbound-varchar-to-char | Cannot change column 'v': used in a foreign key constraint
        mysql/alter-key-to-unindexable | BLOB/TEXT column 'v' used in key specification without a key length
        mysql/alter-long-key | Specified key was too long; max key length is 3072 bytes
        mysql/alter-longer-text-beside-dates | committed
        mysql/alter-longer-text-over-255-bytes-beside-dates | Incorrect date value: '0000-00-00' for column 'd' at row 1
        mysql/alter-longest-text-beside-dates | committed
        mysql/alter-multi-column-check | committed
        mysql/alter-narrowed-digits | Out of range value for column 'v' at row 1
        mysql/alter-narrowed-length | Data truncated for column 'v' at row 1
        mysql/alter-not-null | Invalid use of NULL value
        mysql/alter-number-to-text | committed
        mysql/alter-other-name-computed-column | committed
        mysql/alter-other-name-multi-column-check | committed
        mysql/alter-other-name-plain-index | committed
        mysql/alter-other-name-single-column-check | committed
        mysql/alter-other-name-trigger | committed
        mysql/alter-other-name-view | committed
        mysql/alter-outbound | Referencing column 'a' and referenced column 'id0' in foreign key constraint 'fk_out' are incompatible.
        mysql/alter-outbound-char-to-varchar | Cannot change column 'v': used in a foreign key constraint
        mysql/alter-outbound-longer-binary | Cannot change column 'v': used in a foreign key constraint
        mysql/alter-outbound-longer-bytes | committed
        mysql/alter-outbound-longer-bytes-over-255-bytes | Cannot change column 'v': used in a foreign key constraint
        mysql/alter-outbound-longer-char | Cannot change column 'v': used in a foreign key constraint
        mysql/alter-outbound-longer-text | committed
        mysql/alter-outbound-longer-text-above-255-bytes | committed
        mysql/alter-outbound-longer-text-over-255-bytes | Cannot change column 'v': used in a foreign key constraint
        mysql/alter-outbound-varchar-to-char | Cannot change column 'v': used in a foreign key constraint
        mysql/alter-padding-in-key | Duplicate entry 'a' for key 't.uq_t'
        mysql/alter-plain-index | committed
        mysql/alter-plain-index-over-key-limit | Specified key was too long; max key length is 3072 bytes
        mysql/alter-plain-index-second | committed
        mysql/alter-plain-index-to-unindexable | BLOB/TEXT column 'v' used in key specification without a key length
        mysql/alter-same-type | committed
        mysql/alter-same-type-beside-date-default | Invalid default value for 'd'
        mysql/alter-same-type-beside-dates | committed
        mysql/alter-single-column-check | committed
        mysql/alter-text-to-number | Incorrect integer value: 'a' for column 's' at row 1
        mysql/alter-text-to-point | Cannot get geometry object from data you send to the GEOMETRY field
        mysql/alter-trigger | committed
        mysql/alter-type | committed
        mysql/alter-type-beside-date-default | Invalid default value for 'd'
        mysql/alter-type-beside-dates | Incorrect date value: '0000-00-00' for column 'd' at row 1
        mysql/alter-type-beside-day-out-of-month-default | Invalid default value for 'd'
        mysql/alter-type-beside-new-dates | committed
        mysql/alter-type-beside-zero-datetime-default | Invalid default value for 'd'
        mysql/alter-type-beside-zero-day-default | Invalid default value for 'd'
        mysql/alter-type-beside-zero-month-default | Invalid default value for 'd'
        mysql/alter-type-beside-zero-timestamp-default | Invalid default value for 'd'
        mysql/alter-type-beside-zero-year-default | committed
        mysql/alter-type-over-limit | Column length too big for column 'v' (max = 255); use BLOB or TEXT instead
        mysql/alter-unknown-type | You have an error in your SQL syntax
        mysql/alter-values binary(n) -> varbinary(n) [<] | committed
        mysql/alter-values blob(n) -> blob [] | committed
        mysql/alter-values blob(n) -> blob(n) [<] | committed
        mysql/alter-values blob(n) -> longblob [] | committed
        mysql/alter-values blob(n) -> mediumblob [] | committed
        mysql/alter-values char(n) -> varchar(n) [<] | committed
        mysql/alter-values char(n) -> varchar(n) [=] | committed
        mysql/alter-values char(n) character set latin1 -> char(n) character set latin1 [<] | committed
        mysql/alter-values char(n) character set latin1 -> varchar(n) character set latin1 [<] | committed
        mysql/alter-values char(n) character set latin1 -> varchar(n) character set latin1 [=] | committed
        mysql/alter-values decimal(n,n) -> decimal(n,n) [<,<,int=] | committed
        mysql/alter-values decimal(n,n) -> decimal(n,n) [<,=,int<] | committed
        mysql/alter-values decimal(n,n) unsigned -> decimal(n,n) [<,<,int=] | committed
        mysql/alter-values decimal(n,n) unsigned -> decimal(n,n) [<,=,int<] | committed
        mysql/alter-values decimal(n,n) unsigned -> decimal(n,n) unsigned [<,=,int<] | committed
        mysql/alter-values double unsigned -> double [] | committed
        mysql/alter-values double unsigned -> double(n,n) unsigned [] | committed
        mysql/alter-values double(n,n) -> double [] | committed
        mysql/alter-values double(n,n) -> double(n,n) [<,=,int<] | committed
        mysql/alter-values double(n,n) unsigned -> double [] | committed
        mysql/alter-values double(n,n) unsigned -> double unsigned [] | committed
        mysql/alter-values double(n,n) unsigned -> double(n,n) [<,=,int<] | committed
        mysql/alter-values double(n,n) unsigned -> double(n,n) [=,=,int=] | committed
        mysql/alter-values double(n,n) unsigned -> double(n,n) unsigned [<,=,int<] | committed
        mysql/alter-values double(n,n) unsigned -> double(n,n) unsigned [>,=,int>] | committed
        mysql/alter-values float unsigned -> double [] | committed
        mysql/alter-values float unsigned -> double unsigned [] | committed
        mysql/alter-values float unsigned -> float [] | committed
        mysql/alter-values float unsigned -> float(n,n) unsigned [] | committed
        mysql/alter-values float(n,n) -> double [] | committed
        mysql/alter-values float(n,n) -> float [] | committed
        mysql/alter-values float(n,n) -> float(n,n) [<,=,int<] | committed
        mysql/alter-values float(n,n) unsigned -> double [] | committed
        mysql/alter-values float(n,n) unsigned -> double unsigned [] | committed
        mysql/alter-values float(n,n) unsigned -> float [] | committed
        mysql/alter-values float(n,n) unsigned -> float unsigned [] | committed
        mysql/alter-values float(n,n) unsigned -> float(n,n) [<,=,int<] | committed
        mysql/alter-values float(n,n) unsigned -> float(n,n) [=,=,int=] | committed
        mysql/alter-values float(n,n) unsigned -> float(n,n) unsigned [<,=,int<] | committed
        mysql/alter-values float(n,n) unsigned -> float(n,n) unsigned [>,=,int>] | committed
        mysql/alter-values int unsigned -> int unsigned zerofill [] | committed
        mysql/alter-values int unsigned zerofill -> bigint [] | committed
        mysql/alter-values int unsigned zerofill -> bigint unsigned [] | committed
        mysql/alter-values int unsigned zerofill -> int unsigned [] | committed
        mysql/alter-values mediumint -> bigint [] | committed
        mysql/alter-values mediumint unsigned -> bigint [] | committed
        mysql/alter-values mediumint unsigned -> bigint unsigned [] | committed
        mysql/alter-values mediumint unsigned -> int [] | committed
        mysql/alter-values mediumint unsigned -> int unsigned [] | committed
        mysql/alter-values mediumint unsigned -> int unsigned zerofill [] | committed
        mysql/alter-values smallint -> bigint [] | committed
        mysql/alter-values smallint -> int [] | committed
        mysql/alter-values smallint unsigned -> bigint [] | committed
        mysql/alter-values smallint unsigned -> bigint unsigned [] | committed
        mysql/alter-values smallint unsigned -> int [] | committed
        mysql/alter-values smallint unsigned -> int unsigned [] | committed
        mysql/alter-values smallint unsigned -> int unsigned zerofill [] | committed
        mysql/alter-values smallint unsigned -> mediumint [] | committed
        mysql/alter-values smallint unsigned -> mediumint unsigned [] | committed
        mysql/alter-values text(n) -> longtext [] | committed
        mysql/alter-values text(n) -> mediumtext [] | committed
        mysql/alter-values text(n) -> text [] | committed
        mysql/alter-values text(n) -> text(n) [<] | committed
        mysql/alter-values time(n) -> time(n) [<] | committed
        mysql/alter-values tinyblob -> blob(n) [] | committed
        mysql/alter-values tinyblob -> longblob [] | committed
        mysql/alter-values tinyblob -> mediumblob [] | committed
        mysql/alter-values tinyint -> bigint [] | committed
        mysql/alter-values tinyint -> int [] | committed
        mysql/alter-values tinyint -> mediumint [] | committed
        mysql/alter-values tinyint -> tinyint(n) [] | committed
        mysql/alter-values tinyint unsigned -> bigint [] | committed
        mysql/alter-values tinyint unsigned -> bigint unsigned [] | committed
        mysql/alter-values tinyint unsigned -> int [] | committed
        mysql/alter-values tinyint unsigned -> int unsigned [] | committed
        mysql/alter-values tinyint unsigned -> int unsigned zerofill [] | committed
        mysql/alter-values tinyint unsigned -> mediumint [] | committed
        mysql/alter-values tinyint unsigned -> mediumint unsigned [] | committed
        mysql/alter-values tinyint unsigned -> smallint [] | committed
        mysql/alter-values tinyint unsigned -> smallint unsigned [] | committed
        mysql/alter-values tinyint(n) -> bigint [] | committed
        mysql/alter-values tinyint(n) -> int [] | committed
        mysql/alter-values tinyint(n) -> mediumint [] | committed
        mysql/alter-values tinyint(n) -> smallint [] | committed
        mysql/alter-values tinyint(n) -> tinyint [] | committed
        mysql/alter-values tinytext -> longtext [] | committed
        mysql/alter-values tinytext -> mediumtext [] | committed
        mysql/alter-values tinytext -> text(n) [] | committed
        mysql/alter-values varbinary(n) -> binary(n) [<] | committed
        mysql/alter-values varbinary(n) -> binary(n) [=] | committed
        mysql/alter-values varchar(n) -> char(n) [<] | committed
        mysql/alter-values varchar(n) character set latin1 -> char(n) character set latin1 [<] | committed
        mysql/alter-values varchar(n) character set latin1 -> char(n) character set latin1 [=] | committed
        mysql/alter-values varchar(n) character set latin1 -> varchar(n) character set latin1 [<] | committed
        mysql/alter-values-in-key binary(n) -> varbinary(n) [<] | committed
        mysql/alter-values-in-key char(n) -> varchar(n) [<] | committed
        mysql/alter-values-in-key char(n) -> varchar(n) [=] | committed
        mysql/alter-values-in-key char(n) character set latin1 -> char(n) character set latin1 [<] | committed
        mysql/alter-values-in-key char(n) character set latin1 -> varchar(n) character set latin1 [<] | committed
        mysql/alter-values-in-key char(n) character set latin1 -> varchar(n) character set latin1 [=] | committed
        mysql/alter-values-in-key decimal(n,n) -> decimal(n,n) [<,<,int=] | committed
        mysql/alter-values-in-key decimal(n,n) -> decimal(n,n) [<,=,int<] | committed
        mysql/alter-values-in-key decimal(n,n) unsigned -> decimal(n,n) [<,<,int=] | committed
        mysql/alter-values-in-key decimal(n,n) unsigned -> decimal(n,n) [<,=,int<] | committed
        mysql/alter-values-in-key decimal(n,n) unsigned -> decimal(n,n) unsigned [<,=,int<] | committed
        mysql/alter-values-in-key double unsigned -> double [] | committed
        mysql/alter-values-in-key double unsigned -> double(n,n) unsigned [] | committed
        mysql/alter-values-in-key double(n,n) -> double [] | committed
        mysql/alter-values-in-key double(n,n) -> double(n,n) [<,=,int<] | committed
        mysql/alter-values-in-key double(n,n) unsigned -> double [] | committed
        mysql/alter-values-in-key double(n,n) unsigned -> double unsigned [] | committed
        mysql/alter-values-in-key double(n,n) unsigned -> double(n,n) [<,=,int<] | committed
        mysql/alter-values-in-key double(n,n) unsigned -> double(n,n) [=,=,int=] | committed
        mysql/alter-values-in-key double(n,n) unsigned -> double(n,n) unsigned [<,=,int<] | committed
        mysql/alter-values-in-key double(n,n) unsigned -> double(n,n) unsigned [>,=,int>] | committed
        mysql/alter-values-in-key float unsigned -> double [] | committed
        mysql/alter-values-in-key float unsigned -> double unsigned [] | committed
        mysql/alter-values-in-key float unsigned -> float [] | committed
        mysql/alter-values-in-key float unsigned -> float(n,n) unsigned [] | committed
        mysql/alter-values-in-key float(n,n) -> double [] | committed
        mysql/alter-values-in-key float(n,n) -> float [] | committed
        mysql/alter-values-in-key float(n,n) -> float(n,n) [<,=,int<] | committed
        mysql/alter-values-in-key float(n,n) unsigned -> double [] | committed
        mysql/alter-values-in-key float(n,n) unsigned -> double unsigned [] | committed
        mysql/alter-values-in-key float(n,n) unsigned -> float [] | committed
        mysql/alter-values-in-key float(n,n) unsigned -> float unsigned [] | committed
        mysql/alter-values-in-key float(n,n) unsigned -> float(n,n) [<,=,int<] | committed
        mysql/alter-values-in-key float(n,n) unsigned -> float(n,n) [=,=,int=] | committed
        mysql/alter-values-in-key float(n,n) unsigned -> float(n,n) unsigned [<,=,int<] | committed
        mysql/alter-values-in-key float(n,n) unsigned -> float(n,n) unsigned [>,=,int>] | committed
        mysql/alter-values-in-key int unsigned -> int unsigned zerofill [] | committed
        mysql/alter-values-in-key int unsigned zerofill -> bigint [] | committed
        mysql/alter-values-in-key int unsigned zerofill -> bigint unsigned [] | committed
        mysql/alter-values-in-key int unsigned zerofill -> int unsigned [] | committed
        mysql/alter-values-in-key mediumint -> bigint [] | committed
        mysql/alter-values-in-key mediumint unsigned -> bigint [] | committed
        mysql/alter-values-in-key mediumint unsigned -> bigint unsigned [] | committed
        mysql/alter-values-in-key mediumint unsigned -> int [] | committed
        mysql/alter-values-in-key mediumint unsigned -> int unsigned [] | committed
        mysql/alter-values-in-key mediumint unsigned -> int unsigned zerofill [] | committed
        mysql/alter-values-in-key smallint -> bigint [] | committed
        mysql/alter-values-in-key smallint -> int [] | committed
        mysql/alter-values-in-key smallint unsigned -> bigint [] | committed
        mysql/alter-values-in-key smallint unsigned -> bigint unsigned [] | committed
        mysql/alter-values-in-key smallint unsigned -> int [] | committed
        mysql/alter-values-in-key smallint unsigned -> int unsigned [] | committed
        mysql/alter-values-in-key smallint unsigned -> int unsigned zerofill [] | committed
        mysql/alter-values-in-key smallint unsigned -> mediumint [] | committed
        mysql/alter-values-in-key smallint unsigned -> mediumint unsigned [] | committed
        mysql/alter-values-in-key time(n) -> time(n) [<] | committed
        mysql/alter-values-in-key tinyint -> bigint [] | committed
        mysql/alter-values-in-key tinyint -> int [] | committed
        mysql/alter-values-in-key tinyint -> mediumint [] | committed
        mysql/alter-values-in-key tinyint -> tinyint(n) [] | committed
        mysql/alter-values-in-key tinyint unsigned -> bigint [] | committed
        mysql/alter-values-in-key tinyint unsigned -> bigint unsigned [] | committed
        mysql/alter-values-in-key tinyint unsigned -> int [] | committed
        mysql/alter-values-in-key tinyint unsigned -> int unsigned [] | committed
        mysql/alter-values-in-key tinyint unsigned -> int unsigned zerofill [] | committed
        mysql/alter-values-in-key tinyint unsigned -> mediumint [] | committed
        mysql/alter-values-in-key tinyint unsigned -> mediumint unsigned [] | committed
        mysql/alter-values-in-key tinyint unsigned -> smallint [] | committed
        mysql/alter-values-in-key tinyint unsigned -> smallint unsigned [] | committed
        mysql/alter-values-in-key tinyint(n) -> bigint [] | committed
        mysql/alter-values-in-key tinyint(n) -> int [] | committed
        mysql/alter-values-in-key tinyint(n) -> mediumint [] | committed
        mysql/alter-values-in-key tinyint(n) -> smallint [] | committed
        mysql/alter-values-in-key tinyint(n) -> tinyint [] | committed
        mysql/alter-values-in-key varchar(n) character set latin1 -> varchar(n) character set latin1 [<] | committed
        mysql/alter-view | committed
        mysql/create-table | committed
        mysql/create-table-case-twins | Column 'n' has duplicated value 'b' in ENUM
        mysql/create-table-long-key | Specified key was too long; max key length is 3072 bytes
        mysql/create-table-long-row | Row size too large
        mysql/create-table-over-view | Table 'fresh' already exists
        mysql/create-table-type-over-limit | Column length too big for column 'n' (max = 255); use BLOB or TEXT instead
        mysql/create-table-unknown-type | You have an error in your SQL syntax
        mysql/create-table-with-keys | committed
        mysql/describe-column | committed
        mysql/describe-column-beside-date-default | Invalid default value for 'd'
        mysql/describe-column-beside-dates | committed
        mysql/describe-column-of-computed | committed
        mysql/describe-column-of-dates | committed
        mysql/describe-column-of-zero-date-default | Invalid default value for 'd'
        mysql/describe-table | committed
        mysql/describe-table-beside-date-default | Invalid default value for 'd'
        mysql/drop-auto-increment-primary-key-with-emoji-description | committed
        mysql/drop-column | committed
        mysql/drop-column-beside-date-default | Invalid default value for 'd'
        mysql/drop-column-beside-dates | committed
        mysql/drop-column-computed-column | Column 'a' has a generated column dependency.
        mysql/drop-column-inbound | Cannot drop column 'a': needed in a foreign key constraint 'fk_in' of table 'ox'
        mysql/drop-column-multi-column-check | Check constraint 'ck_h' uses column 'a', hence column cannot be dropped or renamed.
        mysql/drop-column-of-zero-date-default | committed
        mysql/drop-column-outbound | Cannot drop column 'a': needed in a foreign key constraint 'fk_out'
        mysql/drop-column-outbound-composite | Cannot drop column 'a': needed in a foreign key constraint 'fk_out'
        mysql/drop-column-plain-index | committed
        mysql/drop-column-plain-index-second | committed
        mysql/drop-column-single-column-check | committed
        mysql/drop-column-trigger | committed
        mysql/drop-column-view | committed
        mysql/drop-foreign-key | committed
        mysql/drop-foreign-key-beside-date-default | Invalid default value for 'd'
        mysql/drop-foreign-key-cleanup | committed
        mysql/drop-foreign-key-cleanup-beside-dates | committed
        mysql/drop-foreign-key-of-auto-increment | Incorrect table definition; there can be only one auto column and it must be defined as a key
        mysql/drop-foreign-key-shared-index | committed
        mysql/drop-no-primary-key | committed
        mysql/drop-primary-key | committed
        mysql/drop-primary-key-beside-date-default | Invalid default value for 'd'
        mysql/drop-primary-key-beside-dates | Incorrect date value: '0000-00-00' for column 'd' at row 1
        mysql/drop-primary-key-referenced | Cannot drop index 'PRIMARY': needed in a foreign key constraint
        mysql/drop-primary-key-referenced-from-outside | Cannot drop index 'PRIMARY': needed in a foreign key constraint
        mysql/drop-table | committed
        mysql/drop-table-referenced | Cannot drop table 'p' referenced by a foreign key constraint 'fk_c' on table 'c'.
        mysql/drop-table-referenced-from-outside | Cannot drop table 'p' referenced by a foreign key constraint 'fk_in' on table 'ox'.
        mysql/drop-table-with-dependents | committed
        mysql/drop-unique | committed
        mysql/drop-unique-beside-date-default | Invalid default value for 'd'
        mysql/drop-unique-beside-dates | committed
        mysql/drop-unique-of-auto-increment | Incorrect table definition; there can be only one auto column and it must be defined as a key
        mysql/drop-unique-of-auto-increment-with-column | committed
        mysql/drop-unique-referenced | Cannot drop index 'uq_p': needed in a foreign key constraint
        mysql/drop-unique-referenced-from-outside | Cannot drop index 'uq_t': needed in a foreign key constraint
        mysql/drop-unique-supporting-child | Cannot drop index 'uq_c': needed in a foreign key constraint
        mysql/drop-unique-without-primary-key-beside-dates | Incorrect date value: '0000-00-00' for column 'd' at row 1
        mysql/move-column | committed
        mysql/move-column-beside-date-default | Invalid default value for 'd'
        mysql/move-column-beside-dates | committed
        mysql/move-column-of-computed | committed
        mysql/move-column-of-dates | committed
        mysql/move-column-of-zero-date-default | Invalid default value for 'd'
        oracle/add-column | committed
        oracle/add-column-not-null | ORA-01758
        oracle/add-column-type-over-limit | ORA-00910
        oracle/add-column-unknown-type | ORA-00902
        oracle/add-foreign-key-again | committed
        oracle/add-foreign-key-on-new-column | committed
        oracle/add-foreign-key-on-new-table | committed
        oracle/add-foreign-key-orphan | ORA-02298
        oracle/add-foreign-key-other-type | ORA-02267
        oracle/add-foreign-key-without-key | ORA-02270
        oracle/add-primary-key-again | committed
        oracle/add-primary-key-again-over-key-limit | committed
        oracle/add-primary-key-again-over-key-limit-wider-characters | ORA-01450
        oracle/add-primary-key-again-over-unindexable | ORA-02329
        oracle/add-primary-key-duplicates | ORA-02437
        oracle/add-primary-key-long | committed
        oracle/add-primary-key-long-values | ORA-01450
        oracle/add-primary-key-many-columns | ORA-02257
        oracle/add-primary-key-over-unique-made-not-null | committed
        oracle/add-primary-key-over-null | ORA-01449
        oracle/add-primary-key-padding | ORA-02437
        oracle/add-unique-again | committed
        oracle/add-unique-again-over-key-limit | committed
        oracle/add-unique-again-over-key-limit-wider-characters | ORA-01450
        oracle/add-unique-again-over-unindexable | ORA-02329
        oracle/add-unique-duplicates | ORA-02299
        oracle/add-unique-long | committed
        oracle/add-unique-long-values | ORA-01450
        oracle/add-unique-many-columns | ORA-02257
        oracle/add-unique-over-nullable-unique | ORA-02299
        oracle/add-unique-over-unique-made-not-null | committed
        oracle/add-unique-padding | ORA-02299
        oracle/alter-allow-null | committed
        oracle/alter-allow-null-computed-column | committed
        oracle/alter-computed-column | ORA-54031
        oracle/alter-foreign-key-child | ORA-02267
        oracle/alter-foreign-key-child-wider | committed
        oracle/alter-foreign-key-parent | ORA-02267
        oracle/alter-foreign-key-parent-wider | committed
        oracle/alter-inbound | committed
        oracle/alter-inbound-other-name | ORA-02267
        oracle/alter-key-over-key-limit | committed
        oracle/alter-key-over-key-limit-wider-characters | ORA-01450
        oracle/alter-key-to-unindexable | ORA-02329
        oracle/alter-multi-column-check | committed
        oracle/alter-narrowed-digits | ORA-01440
        oracle/alter-narrowed-length | ORA-01441
        oracle/alter-not-null | ORA-02296
        oracle/alter-number-to-text | ORA-01439
        oracle/alter-other-name-computed-column | ORA-54033
        oracle/alter-other-name-multi-column-check | ORA-01463
        oracle/alter-other-name-plain-index | committed
        oracle/alter-other-name-single-column-check | ORA-01463
        oracle/alter-other-name-trigger | committed
        oracle/alter-other-name-view | committed
        oracle/alter-outbound | committed
        oracle/alter-outbound-other-name | ORA-02267
        oracle/alter-padding-in-key | ORA-00001
        oracle/alter-plain-index | committed
        oracle/alter-plain-index-over-key-limit | committed
        oracle/alter-plain-index-over-key-limit-wider-characters | ORA-01450
        oracle/alter-plain-index-second | committed
        oracle/alter-same-type | committed
        oracle/alter-single-column-check | committed
        oracle/alter-text-to-number | ORA-01439
        oracle/alter-trigger | committed
        oracle/alter-trigger-of-column | committed
        oracle/alter-type | committed
        oracle/alter-type-over-limit | ORA-00910
        oracle/alter-unknown-type | ORA-22858
        oracle/alter-values char(n char) -> char(n char) [<] | committed
        oracle/alter-values char(n char) -> varchar2(n char) [<] | committed
        oracle/alter-values char(n char) -> varchar2(n char) [=] | committed
        oracle/alter-values char(n) -> char(n char) [<] | committed
        oracle/alter-values char(n) -> nchar(n) [<] | committed
        oracle/alter-values char(n) -> nvarchar2(n) [<] | committed
        oracle/alter-values char(n) -> varchar2(n char) [<] | committed
        oracle/alter-values char(n) -> varchar2(n char) [=] | committed
        oracle/alter-values char(n) -> varchar2(n) [<] | committed
        oracle/alter-values char(n) -> varchar2(n) [=] | committed
        oracle/alter-values interval day(n) to second(n) -> interval day(n) to second(n) [<,<,int>] | committed
        oracle/alter-values nchar(n) -> nvarchar2(n) [<] | committed
        oracle/alter-values nchar(n) -> nvarchar2(n) [=] | committed
        oracle/alter-values number(*,n) -> number [] | committed
        oracle/alter-values number(*,n) -> number(*,n) [<] | committed
        oracle/alter-values number(n) -> number [] | committed
        oracle/alter-values number(n) -> number(*,n) [>] | committed
        oracle/alter-values number(n) -> number(n,n) [<] | committed
        oracle/alter-values number(n,n) -> number(n,n) [<,<,int=] | committed
        oracle/alter-values nvarchar2(n) -> nchar(n) [<] | committed
        oracle/alter-values nvarchar2(n) -> nchar(n) [=] | committed
        oracle/alter-values varchar2(n char) -> char(n char) [<] | committed
        oracle/alter-values varchar2(n char) -> char(n char) [=] | committed
        oracle/alter-values varchar2(n) -> char(n char) [<] | committed
        oracle/alter-values varchar2(n) -> char(n char) [=] | committed
        oracle/alter-values varchar2(n) -> char(n) [<] | committed
        oracle/alter-values-in-key char(n char) -> char(n char) [<] | committed
        oracle/alter-values-in-key char(n char) -> varchar2(n char) [<] | committed
        oracle/alter-values-in-key char(n char) -> varchar2(n char) [=] | committed
        oracle/alter-values-in-key char(n) -> char(n char) [<] | committed
        oracle/alter-values-in-key char(n) -> nchar(n) [<] | committed
        oracle/alter-values-in-key char(n) -> nvarchar2(n) [<] | committed
        oracle/alter-values-in-key char(n) -> varchar2(n char) [<] | committed
        oracle/alter-values-in-key char(n) -> varchar2(n char) [=] | committed
        oracle/alter-values-in-key char(n) -> varchar2(n) [<] | committed
        oracle/alter-values-in-key char(n) -> varchar2(n) [=] | committed
        oracle/alter-values-in-key interval day(n) to second(n) -> interval day(n) to second(n) [<,<,int>] | committed
        oracle/alter-values-in-key nchar(n) -> nvarchar2(n) [<] | committed
        oracle/alter-values-in-key nchar(n) -> nvarchar2(n) [=] | committed
        oracle/alter-values-in-key number(*,n) -> number [] | committed
        oracle/alter-values-in-key number(*,n) -> number(*,n) [<] | committed
        oracle/alter-values-in-key number(n) -> number [] | committed
        oracle/alter-values-in-key number(n) -> number(*,n) [>] | committed
        oracle/alter-values-in-key number(n) -> number(n,n) [<] | committed
        oracle/alter-values-in-key number(n,n) -> number(n,n) [<,<,int=] | committed
        oracle/alter-view | committed
        oracle/create-table | committed
        oracle/create-table-long-key | committed
        oracle/create-table-over-procedure | ORA-00955
        oracle/create-table-over-sequence | ORA-00955
        oracle/create-table-over-synonym | ORA-00955
        oracle/create-table-over-type | ORA-00955
        oracle/create-table-over-view | ORA-00955
        oracle/create-table-type-over-limit | ORA-00910
        oracle/create-table-unknown-type | ORA-00902
        oracle/create-table-with-keys | committed
        oracle/describe-column | committed
        oracle/describe-table | committed
        oracle/drop-column | committed
        oracle/drop-column-computed-column | ORA-54031
        oracle/drop-column-inbound | ORA-12992
        oracle/drop-column-multi-column-check | ORA-12991
        oracle/drop-column-outbound | committed
        oracle/drop-column-outbound-composite | ORA-12991
        oracle/drop-column-plain-index | committed
        oracle/drop-column-plain-index-second | committed
        oracle/drop-column-single-column-check | committed
        oracle/drop-column-trigger | committed
        oracle/drop-column-trigger-of-column | committed
        oracle/drop-column-view | committed
        oracle/drop-foreign-key | committed
        oracle/drop-no-primary-key | committed
        oracle/drop-primary-key | committed
        oracle/drop-primary-key-referenced | ORA-02273
        oracle/drop-primary-key-referenced-from-outside | ORA-02273
        oracle/drop-table | committed
        oracle/drop-table-referenced | ORA-02449
        oracle/drop-table-referenced-from-outside | ORA-02449
        oracle/drop-table-with-dependents | committed
        oracle/drop-unique | committed
        oracle/drop-unique-referenced | ORA-02273
        oracle/drop-unique-referenced-from-outside | ORA-02273
        """;

    /// <summary>答えの鍵の全部と、見た所</summary>
    public static IReadOnlyDictionary<StatementKey, string> Answers { get; } =
        Lines(AnswerTable)
            .ToDictionary(
                cells => new StatementKey(
                    cells[0],
                    cells[1],
                    Enum.Parse<StatementAnswer>(cells[2]),
                    cells[3]
                ),
                cells => cells[4]
            );

    /// <summary>実 DB で流した行の答え（行の Id → <c>committed</c> か、断った番号）</summary>
    public static IReadOnlyDictionary<string, string> Measured { get; } =
        Lines(MeasuredTable)
            .ToDictionary(cells => cells[0], cells => cells[1], StringComparer.Ordinal);

    /// <summary>実 DB の答えが、記録と同じか（通った行は完全一致・断られた行は、記録した番号か文を含む）</summary>
    public static bool Matches(string answer, string measured) =>
        measured == SyncStatementRunner.Committed
            ? answer == measured
            : answer.Contains(measured, StringComparison.Ordinal);

    /// <summary>行の全部を、答えの組（方言・文の種類・答え・理由の名前）で引いたもの</summary>
    private static readonly Lazy<ILookup<StatementKey, string>> RowIds = new(() =>
        SyncStatementRows.All.ToLookup(
            row => new StatementKey(row.Dialect, row.World().Kind, row.Answer, row.Reason),
            row => row.Id
        )
    );

    /// <summary>
    /// 組の行の全部が記録に在り、どれも同じ側（通ったか、断られたか）か。行の無い組は偽
    /// </summary>
    /// <remarks>1 本でも記録の無い行か逆の側の行があれば、その組の答えは確かめたことにしない。</remarks>
    public static bool AllRowsAnswered(
        StatementKey key,
        bool committed,
        IReadOnlyDictionary<string, string> measured
    ) =>
        RowIds.Value[key].Any()
        && RowIds
            .Value[key]
            .All(id =>
                measured.TryGetValue(id, out var answer)
                && (answer == SyncStatementRunner.Committed) == committed
            );

    /// <summary>DB が必ず断ると、組の行の全部を実 DB で流して確かめた文か（後ろの文は流れない）</summary>
    public static bool StopsForSure(
        string dialect,
        string kind,
        StatementVerdict verdict,
        IReadOnlyDictionary<string, string> measured
    ) =>
        verdict.Answer == StatementAnswer.Refused
        && AllRowsAnswered(
            new StatementKey(dialect, kind, verdict.Answer, verdict.Reason),
            committed: false,
            measured
        );

    /// <summary>一覧に在る組だけを通す（無い組は、行と一緒に足すまで断る）</summary>
    private static StatementVerdict Declared(string dialect, string kind, StatementVerdict verdict)
    {
        var key = new StatementKey(dialect, kind, verdict.Answer, verdict.Reason);

        // 行の無い型の変え方は、型の綴りの総当たりが形ごとに赤にする
        return
            Answers.ContainsKey(key)
            || verdict is { Answer: StatementAnswer.Unmeasured, Reason: TypeSpellingReason }
            ? verdict
            : throw new InvalidOperationException(
                $"答えの一覧に無い組 {key}（{nameof(AnswerTable)} と {nameof(SyncStatementRows)} へ足す）"
            );
    }

    private static IEnumerable<string[]> Lines(string table) =>
        table
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(line => line.Split(" | "));

    /// <summary>文 1 つが流す DDL の並び（方言・文の型 → 種類。DB の事実で流したり流さなかったりする DDL も数える）</summary>
    /// <remarks>
    /// 文の並びだけを見る規則は、1 つの文が 2 本目に流す DDL を見落とす。ここに書いた 2 本目からの DDL は、
    /// <see cref="JudgeAfterFirstDdl"/> か規則 L2 が答える。
    /// </remarks>
    public static IReadOnlyDictionary<(string Dialect, Type Step), string> Ddl { get; } =
        new Dictionary<(string, Type), string>
        {
            [(DialectNames.MySql, typeof(CreateTableStep))] = "CREATE TABLE",
            [(DialectNames.MySql, typeof(DropTableStep))] = "DROP TABLE",
            [(DialectNames.MySql, typeof(AddColumnStep))] = "ADD",
            [(DialectNames.MySql, typeof(AlterColumnStep))] = "MODIFY COLUMN",
            [(DialectNames.MySql, typeof(DropColumnStep))] = "DROP COLUMN",
            // 主キーの AUTO_INCREMENT を外すために、列をカタログの定義で書き直しながら主キーを外す
            [(DialectNames.MySql, typeof(DropPrimaryKeyStep))] =
                "DROP PRIMARY KEY, MODIFY COLUMN, DROP PRIMARY KEY",
            [(DialectNames.MySql, typeof(AddPrimaryKeyStep))] = "ADD",
            // 先頭の列も消す同期では、その AUTO_INCREMENT を外すために、列をカタログの定義で書き直しながら索引を外す
            [(DialectNames.MySql, typeof(DropUniqueConstraintStep))] =
                "DROP INDEX / DROP INDEX, MODIFY COLUMN, DROP INDEX",
            [(DialectNames.MySql, typeof(AddUniqueConstraintStep))] = "ADD",
            // 外部キーのために DB が作った同じ名前の索引を片付ける
            [(DialectNames.MySql, typeof(DropForeignKeyStep))] =
                "DROP FOREIGN KEY, DROP INDEX, RENAME INDEX",
            [(DialectNames.MySql, typeof(AddForeignKeyStep))] = "ADD",
            [(DialectNames.MySql, typeof(SetColumnDescriptionStep))] = "MODIFY COLUMN",
            [(DialectNames.MySql, typeof(MoveColumnStep))] = "MODIFY COLUMN",
            [(DialectNames.Oracle, typeof(CreateTableStep))] = "CREATE TABLE",
            [(DialectNames.Oracle, typeof(DropTableStep))] = "DROP TABLE",
            [(DialectNames.Oracle, typeof(AddColumnStep))] = "ADD",
            [(DialectNames.Oracle, typeof(AlterColumnStep))] = "MODIFY",
            [(DialectNames.Oracle, typeof(DropColumnStep))] = "DROP COLUMN",
            [(DialectNames.Oracle, typeof(DropPrimaryKeyStep))] = "DROP CONSTRAINT",
            [(DialectNames.Oracle, typeof(AddPrimaryKeyStep))] = "ADD",
            [(DialectNames.Oracle, typeof(DropUniqueConstraintStep))] = "DROP CONSTRAINT",
            [(DialectNames.Oracle, typeof(AddUniqueConstraintStep))] = "ADD",
            [(DialectNames.Oracle, typeof(DropForeignKeyStep))] = "DROP CONSTRAINT",
            [(DialectNames.Oracle, typeof(AddForeignKeyStep))] = "ADD",
            [(DialectNames.Oracle, typeof(SetColumnDescriptionStep))] = "COMMENT ON",
        };
}
