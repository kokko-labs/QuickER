using QuickER.Dialects;
using QuickER.Model;
using static QuickER.Tests.Integration.Dialects.DatabaseObjectImportCell;

namespace QuickER.Tests.Integration.Dialects;

/// <summary>取込が読む「データベースにだけある物」の表（物の形 × 5 方言。どの組も、出るか、出ない理由を持つ）</summary>
/// <remarks>
/// <para>
/// 方言ごとの実 DB のクラス（<see cref="DatabaseObjectImportTestsBase"/> の派生）が、自分の方言の列の全部を 1 つの DB に作り、1 回だけ
/// 取り込んで、表ごとの一覧を並びまで比べる。表の名前は行ごとに違うので、1 つの行の失敗がほかの行を巻き込まない。
/// </para>
/// <para>
/// 式と本文には <see cref="BodyMarker"/> を書く。一覧の期待は全部の項目を比べるので、式か本文が名前や列へ漏れると赤になる。
/// </para>
/// <para>
/// 読み取りの条件のうち、次の 2 つは当たる物を作れず、行が無い（未確認。守られている扱いにしない）。SQL Server の
/// <c>is_ms_shipped</c>（DB の部品が作ったトリガーの印で、利用者の文では立たない）と、Oracle の <c>funcidx_status</c>（関数の
/// インデックスの関数が使えなくなった印。インデックスを使えなくする <c>status</c> は行 <c>disabled-index</c> が見る）。
/// </para>
/// </remarks>
internal static class DatabaseObjectImportRows
{
    /// <summary>式・本文・既定値に書く目印（取り込んだ一覧のどこにも現れてはいけない）</summary>
    public const string BodyMarker = "body_marker_7f3a";

    /// <summary>取込の範囲の外のスキーマ（MySQL はデータベース）の名前</summary>
    public const string OtherSchema = "other_scope";

    /// <summary>取込の範囲の外の Oracle の利用者（スキーマ）の名前</summary>
    public const string OtherOracleUser = "QEROTHER";

    private const string NoPrefix = "キーに列の先頭だけを使う形が無い";
    private const string NoExpression = "インデックスに式を書けない（計算列に張る）";
    private const string NoFilter = "一部の行だけのインデックスを作れない";
    private const string NoInclude = "キーでない列を足せない";
    private const string CaseInsensitive = "大文字小文字だけ違う名前を 2 つ作れない";
    private const string UniqueAsConstraint = "一意のインデックスは一意制約として図に入る";
    private const string KeyIndex =
        "主キー・一意制約が作ったインデックスは、図の制約として入っている";
    private const string NotCheck = "NOT NULL は列の属性として図に入る";
    private const string ColumnAttribute = "採番と計算列は、既定値でなく列の属性として取り込む";
    private const string ViewOwned = "ビューは取り込まないので、ビューの物も出ない";

    /// <summary>行（Id は一意）</summary>
    public static IReadOnlyList<DatabaseObjectImportRow> All { get; } =
    [
        new(
            "plain-index",
            "一意でないインデックス（列はインデックスの中の並び）",
            Shows(
                "ix_plain",
                [Index("ix_plain_ba", "b", "a")],
                "CREATE TABLE ix_plain (id INT PRIMARY KEY, a INT, b INT)",
                "CREATE INDEX ix_plain_ba ON ix_plain (b, a)"
            ),
            Shows(
                "ix_plain",
                [Index("ix_plain_ba", "b", "a")],
                "CREATE TABLE ix_plain (id INT PRIMARY KEY, a INT, b INT)",
                "CREATE INDEX ix_plain_ba ON ix_plain (b, a)"
            ),
            Shows(
                "ix_plain",
                [Index("ix_plain_ba", "b", "a")],
                "CREATE TABLE ix_plain (id INT PRIMARY KEY, a INT, b INT)",
                "CREATE INDEX ix_plain_ba ON ix_plain (b, a)"
            ),
            Shows(
                "IX_PLAIN",
                [Index("IX_PLAIN_BA", "B", "A")],
                "CREATE TABLE ix_plain (id NUMBER(10) PRIMARY KEY, a NUMBER(10), b NUMBER(10))",
                "CREATE INDEX ix_plain_ba ON ix_plain (b, a)"
            ),
            Shows(
                "ix_plain",
                [Index("ix_plain_ba", "b", "a")],
                "CREATE TABLE ix_plain (id INTEGER PRIMARY KEY, a INTEGER, b INTEGER)",
                "CREATE INDEX ix_plain_ba ON ix_plain (b, a)"
            )
        ),
        new(
            "unique-index",
            "一意のインデックス（一意でないものより先に並ぶ）",
            Shows(
                "ix_unique",
                [Unique("z_unique", "a"), Index("a_plain", "b")],
                "CREATE TABLE ix_unique (id INT PRIMARY KEY, a INT, b INT)",
                "CREATE INDEX a_plain ON ix_unique (b)",
                "CREATE UNIQUE INDEX z_unique ON ix_unique (a)"
            ),
            Shows(
                "ix_unique",
                [Unique("z_unique", "a"), Index("a_plain", "b")],
                "CREATE TABLE ix_unique (id INT PRIMARY KEY, a INT, b INT)",
                "CREATE INDEX a_plain ON ix_unique (b)",
                "CREATE UNIQUE INDEX z_unique ON ix_unique (a)"
            ),
            Hides(
                UniqueAsConstraint,
                "ix_unique",
                [Index("a_plain", "b")],
                "CREATE TABLE ix_unique (id INT PRIMARY KEY, a INT, b INT)",
                "CREATE INDEX a_plain ON ix_unique (b)",
                "CREATE UNIQUE INDEX z_unique ON ix_unique (a)"
            ),
            Shows(
                "IX_UNIQUE",
                [Unique("Z_UNIQUE", "A"), Index("A_PLAIN", "B")],
                "CREATE TABLE ix_unique (id NUMBER(10) PRIMARY KEY, a NUMBER(10), b NUMBER(10))",
                "CREATE INDEX a_plain ON ix_unique (b)",
                "CREATE UNIQUE INDEX z_unique ON ix_unique (a)"
            ),
            Shows(
                "ix_unique",
                [Unique("z_unique", "a"), Index("a_plain", "b")],
                "CREATE TABLE ix_unique (id INTEGER PRIMARY KEY, a INTEGER, b INTEGER)",
                "CREATE INDEX a_plain ON ix_unique (b)",
                "CREATE UNIQUE INDEX z_unique ON ix_unique (a)"
            )
        ),
        new(
            "key-indexes",
            "主キーと一意制約が作ったインデックス",
            Hides(
                KeyIndex,
                "ix_keys",
                [],
                "CREATE TABLE ix_keys (id INT CONSTRAINT pk_ix_keys PRIMARY KEY, a INT CONSTRAINT uq_ix_keys UNIQUE)"
            ),
            Hides(
                KeyIndex,
                "ix_keys",
                [],
                "CREATE TABLE ix_keys (id INT CONSTRAINT pk_ix_keys PRIMARY KEY, a INT CONSTRAINT uq_ix_keys UNIQUE)"
            ),
            Hides(
                KeyIndex,
                "ix_keys",
                [],
                "CREATE TABLE ix_keys (id INT PRIMARY KEY, a INT, CONSTRAINT uq_ix_keys UNIQUE (a))"
            ),
            Hides(
                KeyIndex,
                "IX_KEYS",
                [],
                "CREATE TABLE ix_keys (id NUMBER(10) CONSTRAINT pk_ix_keys PRIMARY KEY, a NUMBER(10) CONSTRAINT uq_ix_keys UNIQUE)"
            ),
            Hides(
                KeyIndex,
                "ix_keys",
                [],
                "CREATE TABLE ix_keys (id TEXT PRIMARY KEY, a INTEGER, CONSTRAINT uq_ix_keys UNIQUE (a))"
            )
        ),
        new(
            "prefix-primary-key",
            "列の先頭だけを使う主キー",
            Never(NoPrefix),
            Never(NoPrefix),
            Hides(
                KeyIndex,
                "ix_prefix_key",
                [],
                "CREATE TABLE ix_prefix_key (c VARCHAR(100) NOT NULL, PRIMARY KEY (c(10)))"
            ),
            Never(NoPrefix),
            Never(NoPrefix)
        ),
        new(
            "prefix-unique-index",
            "列の先頭だけを使う一意のインデックス（一意制約として図に入らない）",
            Never(NoPrefix),
            Never(NoPrefix),
            Shows(
                "ix_prefix",
                [Unique("ix_prefix_ca", "c", "a")],
                "CREATE TABLE ix_prefix (id INT PRIMARY KEY, c VARCHAR(100), a INT)",
                "CREATE UNIQUE INDEX ix_prefix_ca ON ix_prefix (c(10), a)"
            ),
            Never(NoPrefix),
            Never(NoPrefix)
        ),
        new(
            "expression-index",
            "列と式のインデックス",
            Never(NoExpression),
            Shows(
                "ix_expr",
                [Expression(Index("ix_expr_a", "a"))],
                "CREATE TABLE ix_expr (id INT PRIMARY KEY, a INT, t TEXT)",
                $"CREATE INDEX ix_expr_a ON ix_expr (a, (t || '{BodyMarker}'))"
            ),
            Shows(
                "ix_expr",
                [Expression(Index("ix_expr_a", "a"))],
                "CREATE TABLE ix_expr (id INT PRIMARY KEY, a INT, t VARCHAR(20))",
                $"CREATE INDEX ix_expr_a ON ix_expr (a, (CONCAT(t, '{BodyMarker}')))"
            ),
            Shows(
                "IX_EXPR",
                [Expression(Index("IX_EXPR_A", "A"))],
                "CREATE TABLE ix_expr (id NUMBER(10) PRIMARY KEY, a NUMBER(10), t VARCHAR2(20))",
                $"CREATE INDEX ix_expr_a ON ix_expr (a, t || '{BodyMarker}')"
            ),
            Shows(
                "ix_expr",
                [Expression(Index("ix_expr_a", "a"))],
                "CREATE TABLE ix_expr (id INTEGER PRIMARY KEY, a INTEGER, t TEXT)",
                $"CREATE INDEX ix_expr_a ON ix_expr (a, t || '{BodyMarker}')"
            )
        ),
        new(
            "expression-unique-index",
            "式だけの一意のインデックス（MySQL でも一意制約として図に入らない）",
            Never(NoExpression),
            Shows(
                "ix_expr_uq",
                [Expression(Unique("ix_expr_uq_t"))],
                "CREATE TABLE ix_expr_uq (id INT PRIMARY KEY, t TEXT)",
                $"CREATE UNIQUE INDEX ix_expr_uq_t ON ix_expr_uq ((t || '{BodyMarker}'))"
            ),
            Shows(
                "ix_expr_uq",
                [Expression(Unique("ix_expr_uq_t"))],
                "CREATE TABLE ix_expr_uq (id INT PRIMARY KEY, t VARCHAR(20))",
                $"CREATE UNIQUE INDEX ix_expr_uq_t ON ix_expr_uq ((CONCAT(t, '{BodyMarker}')))"
            ),
            Shows(
                "IX_EXPR_UQ",
                [Expression(Unique("IX_EXPR_UQ_T"))],
                "CREATE TABLE ix_expr_uq (id NUMBER(10) PRIMARY KEY, t VARCHAR2(20))",
                $"CREATE UNIQUE INDEX ix_expr_uq_t ON ix_expr_uq (t || '{BodyMarker}')"
            ),
            Shows(
                "ix_expr_uq",
                [Expression(Unique("ix_expr_uq_t"))],
                "CREATE TABLE ix_expr_uq (id INTEGER PRIMARY KEY, t TEXT)",
                $"CREATE UNIQUE INDEX ix_expr_uq_t ON ix_expr_uq (t || '{BodyMarker}')"
            )
        ),
        new(
            "descending-index",
            "降順の列を持つインデックス（並びの向きは出さない。Oracle は降順の列を式として持つ）",
            Shows(
                "ix_desc",
                [Index("ix_desc_ab", "a", "b")],
                "CREATE TABLE ix_desc (id INT PRIMARY KEY, a INT, b INT)",
                "CREATE INDEX ix_desc_ab ON ix_desc (a, b DESC)"
            ),
            Shows(
                "ix_desc",
                [Index("ix_desc_ab", "a", "b")],
                "CREATE TABLE ix_desc (id INT PRIMARY KEY, a INT, b INT)",
                "CREATE INDEX ix_desc_ab ON ix_desc (a, b DESC)"
            ),
            Shows(
                "ix_desc",
                [Index("ix_desc_ab", "a", "b")],
                "CREATE TABLE ix_desc (id INT PRIMARY KEY, a INT, b INT)",
                "CREATE INDEX ix_desc_ab ON ix_desc (a, b DESC)"
            ),
            Shows(
                "IX_DESC",
                [Expression(Index("IX_DESC_AB", "A"))],
                "CREATE TABLE ix_desc (id NUMBER(10) PRIMARY KEY, a NUMBER(10), b NUMBER(10))",
                "CREATE INDEX ix_desc_ab ON ix_desc (a, b DESC)"
            ),
            Shows(
                "ix_desc",
                [Index("ix_desc_ab", "a", "b")],
                "CREATE TABLE ix_desc (id INTEGER PRIMARY KEY, a INTEGER, b INTEGER)",
                "CREATE INDEX ix_desc_ab ON ix_desc (a, b DESC)"
            )
        ),
        new(
            "partial-index",
            "一部の行だけのインデックス",
            Shows(
                "ix_part",
                [Unique("ix_part_a", "a") with { IsPartial = true }],
                "CREATE TABLE ix_part (id INT PRIMARY KEY, a INT, t VARCHAR(20))",
                $"CREATE UNIQUE INDEX ix_part_a ON ix_part (a) WHERE t = '{BodyMarker}'"
            ),
            Shows(
                "ix_part",
                [Unique("ix_part_a", "a") with { IsPartial = true }],
                "CREATE TABLE ix_part (id INT PRIMARY KEY, a INT, t VARCHAR(20))",
                $"CREATE UNIQUE INDEX ix_part_a ON ix_part (a) WHERE t = '{BodyMarker}'"
            ),
            Never(NoFilter),
            Never(NoFilter),
            Shows(
                "ix_part",
                [Unique("ix_part_a", "a") with { IsPartial = true }],
                "CREATE TABLE ix_part (id INTEGER PRIMARY KEY, a INTEGER, t TEXT)",
                $"CREATE UNIQUE INDEX ix_part_a ON ix_part (a) WHERE t = '{BodyMarker}'"
            )
        ),
        new(
            "included-column",
            "キーでない列を足したインデックス（足した列は出さない）",
            Shows(
                "ix_incl",
                [Index("ix_incl_a", "a")],
                "CREATE TABLE ix_incl (id INT PRIMARY KEY, a INT, b INT)",
                "CREATE INDEX ix_incl_a ON ix_incl (a) INCLUDE (b)"
            ),
            Shows(
                "ix_incl",
                [Index("ix_incl_a", "a")],
                "CREATE TABLE ix_incl (id INT PRIMARY KEY, a INT, b INT)",
                "CREATE INDEX ix_incl_a ON ix_incl (a) INCLUDE (b)"
            ),
            Never(NoInclude),
            Never(NoInclude),
            Never(NoInclude)
        ),
        new(
            "keyless-index",
            "キーの並びを持たない種類のインデックス（列ストア・全文・配列の要素。列の全部を出す）",
            Shows(
                "ix_kind",
                [Index("ix_kind_x", "b", "a")],
                "CREATE TABLE ix_kind (id INT PRIMARY KEY, a INT, b INT)",
                "CREATE NONCLUSTERED COLUMNSTORE INDEX ix_kind_x ON ix_kind (b, a)"
            ),
            Shows(
                "ix_kind",
                [Index("ix_kind_x", "tags")],
                "CREATE TABLE ix_kind (id INT PRIMARY KEY, tags TEXT[])",
                "CREATE INDEX ix_kind_x ON ix_kind USING gin (tags)"
            ),
            Shows(
                "ix_kind",
                [Index("ix_kind_x", "t")],
                "CREATE TABLE ix_kind (id INT PRIMARY KEY, t TEXT)",
                "CREATE FULLTEXT INDEX ix_kind_x ON ix_kind (t)"
            ),
            Hides(
                "LOB の列のために DB が作るインデックスは、利用者が作った物でない",
                "IX_KIND",
                [],
                "CREATE TABLE ix_kind (id NUMBER(10) PRIMARY KEY, t CLOB)"
            ),
            Never("インデックスの種類が 1 つしか無い")
        ),
        new(
            "exclusion-constraint",
            "除外制約（ほかに見せる種類が無いので、裏のインデックスを出す）",
            Never("除外制約が無い"),
            Shows(
                "ix_excl",
                [Index("ix_excl_r", "r")],
                "CREATE TABLE ix_excl (id INT PRIMARY KEY, r INT4RANGE, CONSTRAINT ix_excl_r EXCLUDE USING gist (r WITH &&))"
            ),
            Never("除外制約が無い"),
            Never("除外制約が無い"),
            Never("除外制約が無い")
        ),
        new(
            "disabled-index",
            "使えなくなっているインデックス",
            Shows(
                "ix_off",
                [Index("ix_off_a", "a") with { IsDisabled = true }],
                "CREATE TABLE ix_off (id INT PRIMARY KEY, a INT)",
                "CREATE INDEX ix_off_a ON ix_off (a)",
                "ALTER INDEX ix_off_a ON ix_off DISABLE"
            ),
            Shows(
                "ix_off",
                [Index("ix_off_a", "a") with { IsDisabled = true }],
                "CREATE TABLE ix_off (id INT PRIMARY KEY, a INT)",
                "CREATE INDEX ix_off_a ON ix_off (a)",
                // CREATE INDEX CONCURRENTLY が途中で失敗すると残る状態
                "UPDATE pg_catalog.pg_index SET indisvalid = false WHERE indexrelid = 'ix_off_a'::regclass"
            ),
            Never(
                "インデックスを無効にできない（INVISIBLE は最適化の対象から外すだけで、一意性は守る）"
            ),
            Shows(
                "IX_OFF",
                [Index("IX_OFF_A", "A") with { IsDisabled = true }],
                "CREATE TABLE ix_off (id NUMBER(10) PRIMARY KEY, a NUMBER(10))",
                "CREATE INDEX ix_off_a ON ix_off (a)",
                "ALTER INDEX ix_off_a UNUSABLE"
            ),
            Never("インデックスを無効にできない")
        ),
        new(
            "hypothetical-index",
            "実体の無いインデックス（チューニングの道具が、試すために残す）",
            Hides(
                "DB に実体が無く、一意性も守らない",
                "ix_hypo",
                [],
                "CREATE TABLE ix_hypo (id INT PRIMARY KEY, a INT)",
                "CREATE INDEX ix_hypo_a ON ix_hypo (a) WITH STATISTICS_ONLY = -1"
            ),
            Never("カタログに残る、実体の無いインデックスが無い"),
            Never("カタログに残る、実体の無いインデックスが無い"),
            Never("実体の無いインデックス（NOSEGMENT）は user_indexes に入らない"),
            Never("カタログに残る、実体の無いインデックスが無い")
        ),
        new(
            "partitioning-column",
            "パーティションの列を DB が足すインデックス（足した列は出さず、利用者が書いたパーティションの列は出す）",
            new(
                null,
                [
                    "CREATE PARTITION FUNCTION pf_col (INT) AS RANGE RIGHT FOR VALUES (10)",
                    "CREATE PARTITION SCHEME ps_col AS PARTITION pf_col ALL TO ([PRIMARY])",
                    "CREATE TABLE pc_added (p INT NOT NULL, a INT, b INT) ON ps_col (p)",
                    "CREATE INDEX pc_added_key ON pc_added (a)",
                    "CREATE NONCLUSTERED COLUMNSTORE INDEX pc_added_store ON pc_added (b, a)",
                    "CREATE TABLE pc_written (p INT NOT NULL, a INT, b INT) ON ps_col (p)",
                    "CREATE INDEX pc_written_key ON pc_written (a, p)",
                    "CREATE NONCLUSTERED COLUMNSTORE INDEX pc_written_store ON pc_written (a, p)",
                ],
                new Dictionary<string, DatabaseObject[]>
                {
                    ["pc_added"] = [Index("pc_added_key", "a"), Index("pc_added_store", "b", "a")],
                    ["pc_written"] =
                    [
                        Index("pc_written_key", "a", "p"),
                        Index("pc_written_store", "a", "p"),
                    ],
                }
            ),
            Never("DB がインデックスへ列を足さない"),
            Never("DB がインデックスへ列を足さない"),
            Never("DB がインデックスへ列を足さない"),
            Never("パーティションが無い")
        ),
        new(
            "index-referenced-by-foreign-key",
            "外部キーが参照する一意のインデックス（制約のインデックスと取り違えて落とさない）",
            Shows(
                "ix_ref_parent",
                [Unique("ix_ref_parent_code", "code")],
                "CREATE TABLE ix_ref_parent (id INT PRIMARY KEY, code INT NOT NULL)",
                "CREATE UNIQUE INDEX ix_ref_parent_code ON ix_ref_parent (code)",
                "CREATE TABLE ix_ref_child (id INT PRIMARY KEY, code INT, CONSTRAINT fk_ix_ref FOREIGN KEY (code) REFERENCES ix_ref_parent (code))"
            ),
            Shows(
                "ix_ref_parent",
                [Unique("ix_ref_parent_code", "code")],
                "CREATE TABLE ix_ref_parent (id INT PRIMARY KEY, code INT NOT NULL)",
                "CREATE UNIQUE INDEX ix_ref_parent_code ON ix_ref_parent (code)",
                "CREATE TABLE ix_ref_child (id INT PRIMARY KEY, code INT, CONSTRAINT fk_ix_ref FOREIGN KEY (code) REFERENCES ix_ref_parent (code))"
            ),
            Hides(
                UniqueAsConstraint,
                "ix_ref_parent",
                [],
                "CREATE TABLE ix_ref_parent (id INT PRIMARY KEY, code INT NOT NULL)",
                "CREATE UNIQUE INDEX ix_ref_parent_code ON ix_ref_parent (code)"
            ),
            Never("外部キーは制約だけを参照できる"),
            Shows(
                "ix_ref_parent",
                [Unique("ix_ref_parent_code", "code")],
                "CREATE TABLE ix_ref_parent (id INTEGER PRIMARY KEY, code INTEGER NOT NULL)",
                "CREATE UNIQUE INDEX ix_ref_parent_code ON ix_ref_parent (code)",
                "CREATE TABLE ix_ref_child (id INTEGER PRIMARY KEY, code INTEGER REFERENCES ix_ref_parent (code))"
            )
        ),
        new(
            "foreign-key-side-effects",
            "外部キーのために DB が作った物（MySQL は子の列のインデックス・PostgreSQL は内部のトリガー）",
            Hides(
                "外部キーは図に入り、DB はほかの物を作らない",
                "fk_side_child",
                [],
                "CREATE TABLE fk_side_parent (id INT PRIMARY KEY)",
                "CREATE TABLE fk_side_child (id INT PRIMARY KEY, pid INT, CONSTRAINT fk_side FOREIGN KEY (pid) REFERENCES fk_side_parent (id))"
            ),
            Hides(
                "外部キーは図に入り、DB が作るトリガーは内部のもの",
                "fk_side_child",
                [],
                "CREATE TABLE fk_side_parent (id INT PRIMARY KEY)",
                "CREATE TABLE fk_side_child (id INT PRIMARY KEY, pid INT, CONSTRAINT fk_side FOREIGN KEY (pid) REFERENCES fk_side_parent (id))"
            ),
            Shows(
                "fk_side_child",
                [Index("fk_side", "pid")],
                "CREATE TABLE fk_side_parent (id INT PRIMARY KEY)",
                "CREATE TABLE fk_side_child (id INT PRIMARY KEY, pid INT, CONSTRAINT fk_side FOREIGN KEY (pid) REFERENCES fk_side_parent (id))"
            ),
            Hides(
                "外部キーは図に入り、DB はほかの物を作らない",
                "FK_SIDE_CHILD",
                [],
                "CREATE TABLE fk_side_parent (id NUMBER(10) PRIMARY KEY)",
                "CREATE TABLE fk_side_child (id NUMBER(10) PRIMARY KEY, pid NUMBER(10), CONSTRAINT fk_side FOREIGN KEY (pid) REFERENCES fk_side_parent (id))"
            ),
            Hides(
                "外部キーは図に入り、DB はほかの物を作らない",
                "fk_side_child",
                [],
                "CREATE TABLE fk_side_parent (id INTEGER PRIMARY KEY)",
                "CREATE TABLE fk_side_child (id INTEGER PRIMARY KEY, pid INTEGER REFERENCES fk_side_parent (id))"
            )
        ),
        new(
            "trigger",
            "トリガー",
            Shows(
                "tr_on",
                [Trigger("tr_on_ins")],
                "CREATE TABLE tr_on (id INT PRIMARY KEY, a INT)",
                $"CREATE TRIGGER tr_on_ins ON tr_on AFTER INSERT AS SELECT '{BodyMarker}'"
            ),
            Shows(
                "tr_on",
                [Trigger("tr_on_ins")],
                "CREATE TABLE tr_on (id INT PRIMARY KEY, a INT)",
                TriggerFunction("tr_on_body"),
                $"CREATE TRIGGER tr_on_ins BEFORE INSERT ON tr_on FOR EACH ROW EXECUTE FUNCTION tr_on_body('{BodyMarker}')"
            ),
            Shows(
                "tr_on",
                [Trigger("tr_on_ins")],
                "CREATE TABLE tr_on (id INT PRIMARY KEY, a INT)"
            ) with
            {
                // バイナリログが有効なサーバーでは、トリガーを作るのに管理者の権限が要る
                AdminStatements =
                [
                    $"CREATE TRIGGER tr_on_ins BEFORE INSERT ON tr_on FOR EACH ROW SET @t = '{BodyMarker}'",
                ],
            },
            Shows(
                "TR_ON",
                [Trigger("TR_ON_INS")],
                "CREATE TABLE tr_on (id NUMBER(10) PRIMARY KEY, a NUMBER(10))",
                OracleTrigger("tr_on_ins", "BEFORE INSERT ON tr_on")
            ),
            Shows(
                "tr_on",
                [Trigger("tr_on_ins")],
                "CREATE TABLE tr_on (id INTEGER PRIMARY KEY, a INTEGER)",
                $"CREATE TRIGGER tr_on_ins AFTER INSERT ON tr_on BEGIN SELECT '{BodyMarker}'; END"
            )
        ),
        new(
            "disabled-trigger",
            "無効なトリガー",
            Shows(
                "tr_off",
                [Trigger("tr_off_ins") with { IsDisabled = true }],
                "CREATE TABLE tr_off (id INT PRIMARY KEY)",
                "CREATE TRIGGER tr_off_ins ON tr_off AFTER INSERT AS SELECT 1",
                "DISABLE TRIGGER tr_off_ins ON tr_off"
            ),
            Shows(
                "tr_off",
                [Trigger("tr_off_ins") with { IsDisabled = true }],
                "CREATE TABLE tr_off (id INT PRIMARY KEY)",
                TriggerFunction("tr_off_body"),
                "CREATE TRIGGER tr_off_ins BEFORE INSERT ON tr_off FOR EACH ROW EXECUTE FUNCTION tr_off_body()",
                "ALTER TABLE tr_off DISABLE TRIGGER tr_off_ins"
            ),
            Never("トリガーを無効にできない"),
            Shows(
                "TR_OFF",
                [Trigger("TR_OFF_INS") with { IsDisabled = true }],
                "CREATE TABLE tr_off (id NUMBER(10) PRIMARY KEY)",
                OracleTrigger("tr_off_ins", "BEFORE INSERT ON tr_off"),
                "ALTER TRIGGER tr_off_ins DISABLE"
            ),
            Never("トリガーを無効にできない")
        ),
        new(
            "schema-trigger",
            "スキーマかデータベースの全体に付けたトリガー（表の名前を持たない）",
            Hides(
                "表に付いていないトリガー",
                "tr_scope_t",
                [],
                "CREATE TABLE tr_scope_t (id INT PRIMARY KEY)",
                "CREATE TRIGGER tr_scope ON DATABASE FOR CREATE_SYNONYM AS SELECT 1"
            ),
            Hides(
                "表に付いていないトリガー",
                "tr_scope_t",
                [],
                "CREATE TABLE tr_scope_t (id INT PRIMARY KEY)",
                "CREATE FUNCTION tr_scope_body() RETURNS event_trigger LANGUAGE plpgsql AS $$ BEGIN NULL; END $$",
                "CREATE EVENT TRIGGER tr_scope ON ddl_command_end WHEN TAG IN ('CREATE CAST') EXECUTE FUNCTION tr_scope_body()"
            ),
            Never("表のほかにトリガーを付けられない"),
            Hides(
                "表に付いていないトリガー",
                "TR_SCOPE_T",
                [],
                "CREATE TABLE tr_scope_t (id NUMBER(10) PRIMARY KEY)",
                OracleTrigger("tr_scope", "AFTER GRANT ON SCHEMA")
            ),
            Never("表とビューのほかにトリガーを付けられない")
        ),
        new(
            "view-objects",
            "ビューのトリガーとインデックス（元の表へ付けない）",
            Hides(
                ViewOwned,
                "vw_base",
                [],
                "CREATE TABLE vw_base (id INT PRIMARY KEY, a INT NOT NULL)",
                "CREATE VIEW dbo.vw_indexed WITH SCHEMABINDING AS SELECT id, a FROM dbo.vw_base",
                "CREATE UNIQUE CLUSTERED INDEX vw_indexed_id ON dbo.vw_indexed (id)",
                "CREATE VIEW dbo.vw_plain AS SELECT id FROM dbo.vw_base",
                "CREATE TRIGGER vw_plain_ins ON dbo.vw_plain INSTEAD OF INSERT AS SELECT 1"
            ),
            Hides(
                ViewOwned,
                "vw_base",
                [],
                "CREATE TABLE vw_base (id INT PRIMARY KEY, a INT)",
                "CREATE MATERIALIZED VIEW vw_stored AS SELECT id, a FROM vw_base",
                "CREATE INDEX vw_stored_a ON vw_stored (a)",
                "CREATE VIEW vw_plain AS SELECT id FROM vw_base",
                TriggerFunction("vw_plain_body"),
                "CREATE TRIGGER vw_plain_ins INSTEAD OF INSERT ON vw_plain FOR EACH ROW EXECUTE FUNCTION vw_plain_body()"
            ),
            Never("ビューにトリガーもインデックスも付けられない"),
            Hides(
                ViewOwned,
                "VW_BASE",
                [],
                "CREATE TABLE vw_base (id NUMBER(10) PRIMARY KEY, a NUMBER(10))",
                "CREATE VIEW vw_plain AS SELECT id FROM vw_base",
                OracleTrigger("vw_plain_ins", "INSTEAD OF INSERT ON vw_plain")
            ),
            Hides(
                ViewOwned,
                "vw_base",
                [],
                "CREATE TABLE vw_base (id INTEGER PRIMARY KEY, a INTEGER)",
                "CREATE VIEW vw_plain AS SELECT id FROM vw_base",
                "CREATE TRIGGER vw_plain_ins INSTEAD OF INSERT ON vw_plain BEGIN SELECT 1; END"
            )
        ),
        new(
            "column-check",
            "列 1 つの CHECK 制約（MySQL はカタログに列が無いので、列を出さない）",
            Shows(
                "ck_col",
                [Check("ck_col_t", "t")],
                $"CREATE TABLE ck_col (id INT PRIMARY KEY, t VARCHAR(20) CONSTRAINT ck_col_t CHECK (t <> '{BodyMarker}'))"
            ),
            Shows(
                "ck_col",
                [Check("ck_col_t", "t")],
                $"CREATE TABLE ck_col (id INT PRIMARY KEY, t VARCHAR(20) CONSTRAINT ck_col_t CHECK (t <> '{BodyMarker}'))"
            ),
            Shows(
                "ck_col",
                [Check("ck_col_t")],
                $"CREATE TABLE ck_col (id INT PRIMARY KEY, t VARCHAR(20) CONSTRAINT ck_col_t CHECK (t <> '{BodyMarker}'))"
            ),
            Shows(
                "CK_COL",
                [Check("CK_COL_T", "T")],
                $"CREATE TABLE ck_col (id NUMBER(10) PRIMARY KEY, t VARCHAR2(20) CONSTRAINT ck_col_t CHECK (t <> '{BodyMarker}'))"
            ),
            Hides(
                "CHECK は CREATE TABLE の文の中にしか無く、文を解いて探さない",
                "ck_col",
                [],
                $"CREATE TABLE ck_col (id INTEGER PRIMARY KEY, t TEXT CONSTRAINT ck_col_t CHECK (t <> '{BodyMarker}'))"
            )
        ),
        new(
            "table-check",
            "複数の列の CHECK 制約（列は表の列の並び。SQL Server はカタログに列が無い）",
            Shows(
                "ck_tab",
                [Check("ck_tab_ab")],
                "CREATE TABLE ck_tab (id INT PRIMARY KEY, b INT, a INT, CONSTRAINT ck_tab_ab CHECK (a > b))"
            ),
            Shows(
                "ck_tab",
                [Check("ck_tab_ab", "b", "a")],
                "CREATE TABLE ck_tab (id INT PRIMARY KEY, b INT, a INT, CONSTRAINT ck_tab_ab CHECK (a > b))"
            ),
            Shows(
                "ck_tab",
                [Check("ck_tab_ab")],
                "CREATE TABLE ck_tab (id INT PRIMARY KEY, b INT, a INT, CONSTRAINT ck_tab_ab CHECK (a > b))"
            ),
            Shows(
                "CK_TAB",
                [Check("CK_TAB_AB", "B", "A")],
                "CREATE TABLE ck_tab (id NUMBER(10) PRIMARY KEY, b NUMBER(10), a NUMBER(10), CONSTRAINT ck_tab_ab CHECK (a > b))"
            ),
            Hides(
                "CHECK は CREATE TABLE の文の中にしか無く、文を解いて探さない",
                "ck_tab",
                [],
                "CREATE TABLE ck_tab (id INTEGER PRIMARY KEY, b INTEGER, a INTEGER, CONSTRAINT ck_tab_ab CHECK (a > b))"
            )
        ),
        new(
            "columnless-check",
            "列を使わない CHECK 制約",
            Shows(
                "ck_none",
                [Check("ck_none_c")],
                "CREATE TABLE ck_none (id INT PRIMARY KEY, CONSTRAINT ck_none_c CHECK (1 = 1))"
            ),
            Shows(
                "ck_none",
                [Check("ck_none_c")],
                "CREATE TABLE ck_none (id INT PRIMARY KEY, CONSTRAINT ck_none_c CHECK (1 = 1))"
            ),
            Shows(
                "ck_none",
                [Check("ck_none_c")],
                "CREATE TABLE ck_none (id INT PRIMARY KEY, CONSTRAINT ck_none_c CHECK (1 = 1))"
            ),
            Shows(
                "CK_NONE",
                [Check("CK_NONE_C")],
                "CREATE TABLE ck_none (id NUMBER(10) PRIMARY KEY, CONSTRAINT ck_none_c CHECK (1 = 1))"
            ),
            Hides(
                "CHECK は CREATE TABLE の文の中にしか無く、文を解いて探さない",
                "ck_none",
                [],
                "CREATE TABLE ck_none (id INTEGER PRIMARY KEY, CONSTRAINT ck_none_c CHECK (1 = 1))"
            )
        ),
        new(
            "disabled-check",
            "無効な CHECK 制約",
            Shows(
                "ck_off",
                [Check("ck_off_a", "a") with { IsDisabled = true }],
                "CREATE TABLE ck_off (id INT PRIMARY KEY, a INT CONSTRAINT ck_off_a CHECK (a > 0))",
                "ALTER TABLE ck_off NOCHECK CONSTRAINT ck_off_a"
            ),
            Never("CHECK を無効にできない"),
            Shows(
                "ck_off",
                [Check("ck_off_a") with { IsDisabled = true }],
                "CREATE TABLE ck_off (id INT PRIMARY KEY, a INT, CONSTRAINT ck_off_a CHECK (a > 0) NOT ENFORCED)"
            ),
            Shows(
                "CK_OFF",
                [Check("CK_OFF_A", "A") with { IsDisabled = true }],
                "CREATE TABLE ck_off (id NUMBER(10) PRIMARY KEY, a NUMBER(10) CONSTRAINT ck_off_a CHECK (a > 0) DISABLE)"
            ),
            Never("CHECK を無効にできない")
        ),
        new(
            "not-null",
            "NOT NULL（Oracle はカタログに CHECK として持つ）",
            Hides(NotCheck, "nn", [], "CREATE TABLE nn (id INT PRIMARY KEY, a INT NOT NULL)"),
            Hides(NotCheck, "nn", [], "CREATE TABLE nn (id INT PRIMARY KEY, a INT NOT NULL)"),
            Hides(NotCheck, "nn", [], "CREATE TABLE nn (id INT PRIMARY KEY, a INT NOT NULL)"),
            Hides(
                NotCheck,
                "NN",
                [],
                "CREATE TABLE nn (id NUMBER(10) PRIMARY KEY, a NUMBER(10) NOT NULL, \"Mixed\" NUMBER(10) CONSTRAINT nn_named NOT NULL)"
            ),
            Hides(
                NotCheck,
                "nn",
                [],
                "CREATE TABLE nn (id INTEGER PRIMARY KEY, a INTEGER NOT NULL)"
            )
        ),
        new(
            "column-default",
            "既定値のある列（表に 1 件。列は表の列の並び）",
            Shows(
                "df",
                [Default("b", "a")],
                $"CREATE TABLE df (id INT PRIMARY KEY, b VARCHAR(20) DEFAULT '{BodyMarker}', c INT, a INT DEFAULT 1)"
            ),
            Shows(
                "df",
                [Default("b", "a")],
                $"CREATE TABLE df (id INT PRIMARY KEY, b VARCHAR(20) DEFAULT '{BodyMarker}', c INT, a INT DEFAULT 1)"
            ),
            Shows(
                "df",
                [Default("b", "a")],
                $"CREATE TABLE df (id INT PRIMARY KEY, b VARCHAR(20) DEFAULT '{BodyMarker}', c INT, a INT DEFAULT 1)"
            ),
            Shows(
                "DF",
                [Default("B", "A")],
                $"CREATE TABLE df (id NUMBER(10) PRIMARY KEY, b VARCHAR2(20) DEFAULT '{BodyMarker}', c NUMBER(10), a NUMBER(10) DEFAULT 1)"
            ),
            Shows(
                "df",
                [Default("b", "a")],
                $"CREATE TABLE df (id INTEGER PRIMARY KEY, b TEXT DEFAULT '{BodyMarker}', c INTEGER, a INTEGER DEFAULT 1)"
            )
        ),
        new(
            "numbered-and-computed",
            "採番の列と計算列",
            Hides(
                ColumnAttribute,
                "gen",
                [],
                "CREATE TABLE gen (id INT IDENTITY(1,1) PRIMARY KEY, a INT, g AS (a + 1))"
            ),
            Hides(
                ColumnAttribute,
                "gen",
                [],
                "CREATE TABLE gen (id INT GENERATED ALWAYS AS IDENTITY PRIMARY KEY, s SERIAL, a INT, g INT GENERATED ALWAYS AS (a + 1) STORED)"
            ),
            Hides(
                ColumnAttribute,
                "gen",
                [],
                "CREATE TABLE gen (id INT AUTO_INCREMENT PRIMARY KEY, a INT, g INT AS (a + 1) STORED)"
            ),
            Hides(
                ColumnAttribute,
                "GEN",
                [],
                "CREATE TABLE gen (id NUMBER(10) GENERATED ALWAYS AS IDENTITY PRIMARY KEY, a NUMBER(10), g NUMBER(10) GENERATED ALWAYS AS (a + 1) VIRTUAL)"
            ),
            Hides(
                ColumnAttribute,
                "gen",
                [],
                "CREATE TABLE gen (id INTEGER PRIMARY KEY AUTOINCREMENT, a INTEGER, g INTEGER GENERATED ALWAYS AS (a + 1) STORED)"
            )
        ),
        new(
            "inbound-foreign-key",
            "取込の範囲の外の表からの外部キー",
            Hides(
                "どのスキーマの表も取り込むので、範囲の外の表が無い",
                "in_parent",
                [],
                "CREATE TABLE in_parent (id INT PRIMARY KEY)",
                $"CREATE TABLE {OtherSchema}.in_child (id INT PRIMARY KEY, pid INT, CONSTRAINT fk_in FOREIGN KEY (pid) REFERENCES dbo.in_parent (id))"
            ),
            Hides(
                "取込が読まない",
                "in_parent",
                [],
                "CREATE TABLE in_parent (id INT PRIMARY KEY)",
                $"CREATE TABLE {OtherSchema}.in_child (id INT PRIMARY KEY, pid INT, CONSTRAINT fk_in FOREIGN KEY (pid) REFERENCES public.in_parent (id))"
            ),
            Shows(
                "in_parent",
                [Inbound("fk_in", $"{OtherSchema}.in_child", "id")],
                "CREATE TABLE in_parent (id INT PRIMARY KEY)"
            ) with
            {
                AdminStatements =
                [
                    $"CREATE TABLE {OtherSchema}.in_child (id INT PRIMARY KEY, pid INT, CONSTRAINT fk_in FOREIGN KEY (pid) REFERENCES test.in_parent (id))",
                ],
            },
            Shows(
                "IN_PARENT",
                [Inbound("FK_IN", $"{OtherOracleUser}.IN_CHILD", "ID")],
                "CREATE TABLE in_parent (id NUMBER(10) PRIMARY KEY)",
                $"GRANT REFERENCES ON in_parent TO {OtherOracleUser}"
            ) with
            {
                AdminStatements =
                [
                    $"CREATE TABLE {OtherOracleUser}.in_child (id NUMBER(10) PRIMARY KEY, pid NUMBER(10), CONSTRAINT fk_in FOREIGN KEY (pid) REFERENCES ORACLE.in_parent (id))",
                    $"GRANT SELECT ON {OtherOracleUser}.in_child TO ORACLE",
                ],
            },
            Never("外部キーはほかのファイルの表を参照できない")
        ),
        new(
            "disabled-foreign-key",
            "無効な外部キー（図に入らない。SQL Server は名前だけを読んでいる）",
            Shows(
                "fk_off_child",
                [Disabled("fk_off")],
                "CREATE TABLE fk_off_parent (id INT PRIMARY KEY)",
                "CREATE TABLE fk_off_child (id INT PRIMARY KEY, pid INT, CONSTRAINT fk_off FOREIGN KEY (pid) REFERENCES fk_off_parent (id))",
                "ALTER TABLE fk_off_child NOCHECK CONSTRAINT fk_off"
            ),
            Never("外部キーを無効にできない"),
            Never("外部キーを無効にできない"),
            Shows(
                "FK_OFF_CHILD",
                [Disabled("FK_OFF", "PID")],
                "CREATE TABLE fk_off_parent (id NUMBER(10) PRIMARY KEY)",
                "CREATE TABLE fk_off_child (id NUMBER(10) PRIMARY KEY, pid NUMBER(10), CONSTRAINT fk_off FOREIGN KEY (pid) REFERENCES fk_off_parent (id) DISABLE)"
            ),
            Never("外部キーを表ごとに無効にできない")
        ),
        new(
            "disabled-unique-constraint",
            "無効な一意制約（図に入らない）",
            Never("一意制約を無効にできない（無効にできるのは裏のインデックス）"),
            Never("一意制約を無効にできない"),
            Never("一意制約を無効にできない"),
            Shows(
                "UQ_OFF",
                [Disabled("UQ_OFF_BA", "B", "A")],
                "CREATE TABLE uq_off (id NUMBER(10) PRIMARY KEY, a NUMBER(10), b NUMBER(10), CONSTRAINT uq_off_ba UNIQUE (b, a) DISABLE)"
            ),
            Never("一意制約を無効にできない")
        ),
        new(
            "excluded-twin-table",
            "大文字小文字だけ違うために取り込まなかった表の物（残した表へ付けない）",
            Never(CaseInsensitive),
            Hides(
                "取り込まなかった表の物",
                "Dup",
                [Index("ix_kept", "a"), Default("a")],
                "CREATE TABLE \"Dup\" (id INT PRIMARY KEY, a INT DEFAULT 1)",
                "CREATE INDEX ix_kept ON \"Dup\" (a)",
                "CREATE TABLE \"dup\" (id INT PRIMARY KEY, b INT DEFAULT 1 CONSTRAINT ck_dropped CHECK (b > 0))",
                "CREATE INDEX ix_dropped ON \"dup\" (b)",
                TriggerFunction("dup_body"),
                "CREATE TRIGGER tr_dropped BEFORE INSERT ON \"dup\" FOR EACH ROW EXECUTE FUNCTION dup_body()"
            ),
            Hides(
                "取り込まなかった表の物",
                "Dup",
                [Index("ix_kept", "a"), Default("a")],
                "CREATE TABLE `Dup` (id INT PRIMARY KEY, a INT DEFAULT 1)",
                "CREATE INDEX ix_kept ON `Dup` (a)",
                "CREATE TABLE `dup` (id INT PRIMARY KEY, b INT DEFAULT 1, CONSTRAINT ck_dropped CHECK (b > 0))",
                "CREATE INDEX ix_dropped ON `dup` (b)"
            ) with
            {
                AdminStatements =
                [
                    "CREATE TRIGGER tr_dropped BEFORE INSERT ON `dup` FOR EACH ROW SET @t = 1",
                ],
            },
            Hides(
                "取り込まなかった表の物",
                "DUP",
                [Index("IX_KEPT", "A"), Default("A")],
                "CREATE TABLE \"DUP\" (id NUMBER(10) PRIMARY KEY, a NUMBER(10) DEFAULT 1)",
                "CREATE INDEX ix_kept ON \"DUP\" (a)",
                "CREATE TABLE \"dup\" (id NUMBER(10) PRIMARY KEY, b NUMBER(10) DEFAULT 1 CONSTRAINT ck_dropped CHECK (b > 0))",
                "CREATE INDEX ix_dropped ON \"dup\" (b)",
                OracleTrigger("tr_dropped", "BEFORE INSERT ON \"dup\"")
            ),
            Never(CaseInsensitive)
        ),
        new(
            "excluded-twin-column",
            "大文字小文字だけ違うために取り込まなかった列の物（DB の綴りのまま出し、残した列の名前にしない）",
            Never(CaseInsensitive),
            Shows(
                "twin_col",
                [Index("ix_twin", "a"), Check("ck_twin", "a")],
                "CREATE TABLE twin_col (id INT PRIMARY KEY, \"A\" INT, a INT CONSTRAINT ck_twin CHECK (a > 0))",
                "CREATE INDEX ix_twin ON twin_col (a)"
            ),
            Never(CaseInsensitive),
            Shows(
                "TWIN_COL",
                [Index("IX_TWIN", "a"), Check("CK_TWIN", "a")],
                "CREATE TABLE twin_col (id NUMBER(10) PRIMARY KEY, a NUMBER(10), \"a\" NUMBER(10) CONSTRAINT ck_twin CHECK (\"a\" > 0))",
                "CREATE INDEX ix_twin ON twin_col (\"a\")"
            ),
            Never(CaseInsensitive)
        ),
        new(
            "padded-table",
            "前に空白のある名前の表（空白を除いた表へ付ける）",
            Shows(
                "pad",
                [Index("ix_pad", "a"), Default("a")],
                "CREATE TABLE [ pad] (id INT PRIMARY KEY, a INT DEFAULT 1)",
                "CREATE INDEX ix_pad ON [ pad] (a)"
            ),
            Shows(
                "pad",
                [Index("ix_pad", "a"), Default("a")],
                "CREATE TABLE \" pad\" (id INT PRIMARY KEY, a INT DEFAULT 1)",
                "CREATE INDEX ix_pad ON \" pad\" (a)"
            ),
            Shows(
                "pad",
                [Index("ix_pad", "a"), Default("a")],
                "CREATE TABLE ` pad` (id INT PRIMARY KEY, a INT DEFAULT 1)",
                "CREATE INDEX ix_pad ON ` pad` (a)"
            ),
            Shows(
                "PAD",
                [Index("IX_PAD", "A"), Default("A")],
                "CREATE TABLE \" PAD\" (id NUMBER(10) PRIMARY KEY, a NUMBER(10) DEFAULT 1)",
                "CREATE INDEX ix_pad ON \" PAD\" (a)"
            ),
            Shows(
                "pad",
                [Index("ix_pad", "a"), Default("a")],
                "CREATE TABLE \" pad\" (id INTEGER PRIMARY KEY, a INTEGER DEFAULT 1)",
                "CREATE INDEX ix_pad ON \" pad\" (a)"
            )
        ),
        new(
            "same-table-in-other-schema",
            "ほかのスキーマの同じ名前の表の物（取り込んだ表へ付けない。SQL Server はその表へ付ける）",
            new(
                null,
                [
                    "CREATE TABLE same_name (id INT PRIMARY KEY, a INT)",
                    $"CREATE TABLE {OtherSchema}.same_name (id INT PRIMARY KEY, a INT CONSTRAINT ck_same CHECK (a > 0))",
                    $"CREATE INDEX ix_same ON {OtherSchema}.same_name (a)",
                    $"CREATE TRIGGER {OtherSchema}.tr_same ON {OtherSchema}.same_name AFTER INSERT AS SELECT 1",
                ],
                new Dictionary<string, DatabaseObject[]>
                {
                    ["same_name"] = [],
                    [$"{OtherSchema}.same_name"] =
                    [
                        Index("ix_same", "a"),
                        Trigger("tr_same"),
                        Check("ck_same", "a"),
                    ],
                }
            ),
            Hides(
                "取込の範囲の外の表の物",
                "same_name",
                [],
                "CREATE TABLE same_name (id INT PRIMARY KEY, a INT)",
                $"CREATE TABLE {OtherSchema}.same_name (id INT PRIMARY KEY, a INT CONSTRAINT ck_same CHECK (a > 0))",
                $"CREATE INDEX ix_same ON {OtherSchema}.same_name (a)",
                TriggerFunction("same_body"),
                $"CREATE TRIGGER tr_same BEFORE INSERT ON {OtherSchema}.same_name FOR EACH ROW EXECUTE FUNCTION same_body()"
            ),
            Hides(
                "取込の範囲の外の表の物",
                "same_name",
                [],
                "CREATE TABLE same_name (id INT PRIMARY KEY, a INT)"
            ) with
            {
                AdminStatements =
                [
                    $"CREATE TABLE {OtherSchema}.same_name (id INT PRIMARY KEY, a INT, INDEX ix_same (a), CONSTRAINT ck_same CHECK (a > 0))",
                    $"CREATE TRIGGER {OtherSchema}.tr_same BEFORE INSERT ON {OtherSchema}.same_name FOR EACH ROW SET @t = 1",
                ],
            },
            Hides(
                "取込の範囲の外の表の物",
                "SAME_NAME",
                [],
                "CREATE TABLE same_name (id NUMBER(10) PRIMARY KEY, a NUMBER(10))"
            ) with
            {
                AdminStatements =
                [
                    $"CREATE TABLE {OtherOracleUser}.same_name (id NUMBER(10) PRIMARY KEY, a NUMBER(10) CONSTRAINT ck_same CHECK (a > 0))",
                    $"CREATE INDEX {OtherOracleUser}.ix_same ON {OtherOracleUser}.same_name (a)",
                    $"GRANT SELECT ON {OtherOracleUser}.same_name TO ORACLE",
                    // 自分の物を、ほかのスキーマの表に付けた形（自分の同じ名前の表の物に見せない）
                    $"CREATE INDEX ORACLE.ix_mine_elsewhere ON {OtherOracleUser}.same_name (a, id)",
                    OracleTrigger(
                        "ORACLE.tr_mine_elsewhere",
                        $"BEFORE INSERT ON {OtherOracleUser}.same_name"
                    ),
                ],
            },
            Never("1 つの接続が取り込むファイルは 1 つで、スキーマが無い")
        ),
        new(
            "sync-auxiliary-objects",
            "双方向同期が取り込んだ表に付けた物（DB に在るので、そのまま出す）",
            Never("双方向同期が DB に物を足すのは、ローカルの SQLite だけ"),
            Never("双方向同期が DB に物を足すのは、ローカルの SQLite だけ"),
            Never("双方向同期が DB に物を足すのは、ローカルの SQLite だけ"),
            Never("双方向同期が DB に物を足すのは、ローカルの SQLite だけ"),
            Shows(
                "sync_aux",
                [Index("quicker_sync_ix", "a"), Trigger("quicker_sync_tr")],
                "CREATE TABLE sync_aux (id INTEGER PRIMARY KEY, a INTEGER)",
                "CREATE INDEX quicker_sync_ix ON sync_aux (a)",
                "CREATE TRIGGER quicker_sync_tr AFTER INSERT ON sync_aux BEGIN SELECT 1; END"
            )
        ),
        new(
            "partitioned-table",
            "親に付けた物が子パーティションへ写る表（子は取り込まないので、親の分だけが出る）",
            Never("子パーティションを別の表として持たない"),
            Shows(
                "part",
                [Index("ix_part_all", "a"), Trigger("tr_part"), Check("ck_part", "a")],
                "CREATE TABLE part (id INT, a INT CONSTRAINT ck_part CHECK (a > 0)) PARTITION BY RANGE (id)",
                "CREATE TABLE part_1 PARTITION OF part FOR VALUES FROM (0) TO (10)",
                "CREATE INDEX ix_part_all ON part (a)",
                TriggerFunction("part_body"),
                "CREATE TRIGGER tr_part AFTER INSERT ON part FOR EACH ROW EXECUTE FUNCTION part_body()"
            ),
            Never("子パーティションを別の表として持たない"),
            Never("子パーティションを別の表として持たない"),
            Never("パーティションが無い")
        ),
    ];

    /// <summary>方言の答えを引く</summary>
    /// <param name="row">行</param>
    /// <param name="dialect">方言の名前</param>
    public static DatabaseObjectImportCell CellFor(DatabaseObjectImportRow row, string dialect) =>
        dialect switch
        {
            DialectNames.SqlServer => row.SqlServer,
            DialectNames.PostgreSql => row.PostgreSql,
            DialectNames.MySql => row.MySql,
            DialectNames.Oracle => row.Oracle,
            DialectNames.Sqlite => row.Sqlite,
            _ => throw new ArgumentOutOfRangeException(nameof(dialect), dialect, null),
        };

    private static DatabaseObject Index(string name, params string[] columns) =>
        new()
        {
            Kind = DatabaseObjectKind.Index,
            Name = name,
            Columns = columns,
        };

    private static DatabaseObject Unique(string name, params string[] columns) =>
        Index(name, columns) with
        {
            IsUnique = true,
        };

    private static DatabaseObject Expression(DatabaseObject index) =>
        index with
        {
            HasExpression = true,
        };

    private static DatabaseObject Trigger(string name) =>
        new() { Kind = DatabaseObjectKind.Trigger, Name = name };

    private static DatabaseObject Check(string name, params string[] columns) =>
        new()
        {
            Kind = DatabaseObjectKind.CheckConstraint,
            Name = name,
            Columns = columns,
        };

    private static DatabaseObject Default(params string[] columns) =>
        new() { Kind = DatabaseObjectKind.ColumnDefault, Columns = columns };

    private static DatabaseObject Inbound(string name, string table, params string[] columns) =>
        new()
        {
            Kind = DatabaseObjectKind.InboundForeignKey,
            Name = name,
            Columns = columns,
            OtherTable = table,
        };

    private static DatabaseObject Disabled(string name, params string[] columns) =>
        new()
        {
            Kind = DatabaseObjectKind.DisabledConstraint,
            Name = name,
            Columns = columns,
        };

    /// <summary>PostgreSQL のトリガーの関数（トリガーは名前だけで関数を指す）</summary>
    private static string TriggerFunction(string name) =>
        $"CREATE FUNCTION {name}() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN PERFORM '{BodyMarker}'; RETURN NEW; END $$";

    /// <summary>Oracle のトリガー（本文に <c>;</c> を含むので、文を分けずに 1 つで流す）</summary>
    private static string OracleTrigger(string name, string target) =>
        $"CREATE TRIGGER {name} {target} DECLARE v VARCHAR2(20); BEGIN v := '{BodyMarker}'; END;";
}
