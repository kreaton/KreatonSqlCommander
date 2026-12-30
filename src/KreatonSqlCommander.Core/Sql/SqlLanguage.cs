using KreatonSqlCommander.Core.Data;

namespace KreatonSqlCommander.Core.Sql;

public sealed record SqlFunction(string Name, string Signature, string Description, string Group);

/// <summary>Keywords, types and functions for one SQL dialect.</summary>
public sealed class SqlLanguage
{
    public DbKind Kind { get; }
    public string DisplayName => Kind == DbKind.Sqlite ? "SQLite" : "MariaDB";
    public IReadOnlyList<string> Keywords { get; }
    public IReadOnlySet<string> ReservedWords { get; }
    public IReadOnlyList<string> Types { get; }
    public IReadOnlyList<SqlFunction> Functions { get; }
    readonly Dictionary<string, SqlFunction> _byName;

    static readonly SqlLanguage Lite = new(DbKind.Sqlite), Maria = new(DbKind.MariaDb);
    public static SqlLanguage For(DbKind kind) => kind == DbKind.Sqlite ? Lite : Maria;
    public SqlFunction? FindFunction(string name) => _byName.GetValueOrDefault(name);

    SqlLanguage(DbKind kind)
    {
        Kind = kind;
        var own = kind == DbKind.Sqlite ? SqliteWords : MariaWords;
        Keywords = Split(CommonWords + " " + own).Distinct().Order().ToList();
        Types = Split(kind == DbKind.Sqlite ? SqliteTypes : MariaTypes).ToList();
        var reserved = new HashSet<string>(Split(ReservedCommon + " " + (kind == DbKind.Sqlite ? ReservedSqlite : ReservedMaria)), StringComparer.OrdinalIgnoreCase);
        ReservedWords = reserved;
        Functions = Parse(CommonFunctions).Concat(Parse(kind == DbKind.Sqlite ? SqliteFunctions : MariaFunctions))
            .GroupBy(f => f.Name).Select(g => g.Last()).OrderBy(f => f.Name).ToList();
        _byName = Functions.ToDictionary(f => f.Name, StringComparer.OrdinalIgnoreCase);
    }

    static IEnumerable<string> Split(string s) => s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    static IEnumerable<SqlFunction> Parse(string text)
    {
        string group = "";
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            if (line[0] == '#') { group = line[1..].Trim(); continue; }
            var parts = line.Split('~', 2);
            yield return new SqlFunction(parts[0][..parts[0].IndexOf('(')], parts[0].Trim(), parts[1].Trim(), group);
        }
    }

    const string CommonWords = """
        SELECT FROM WHERE GROUP BY HAVING ORDER LIMIT OFFSET DISTINCT ALL AS JOIN INNER LEFT RIGHT CROSS OUTER NATURAL ON USING
        UNION INTERSECT EXCEPT WITH RECURSIVE INSERT INTO VALUES UPDATE SET DELETE CREATE TABLE VIEW INDEX TRIGGER DROP ALTER ADD
        COLUMN RENAME TO PRIMARY KEY FOREIGN REFERENCES UNIQUE CHECK DEFAULT CONSTRAINT NOT NULL AND OR IN IS LIKE BETWEEN EXISTS
        CASE WHEN THEN ELSE END ASC DESC BEGIN COMMIT ROLLBACK TRANSACTION SAVEPOINT RELEASE IF REPLACE TEMPORARY CAST COLLATE
        EXPLAIN ANALYZE OVER PARTITION ROWS RANGE PRECEDING FOLLOWING UNBOUNDED CURRENT ROW WINDOW CASCADE RESTRICT ACTION NO
        BEFORE AFTER FOR EACH CURRENT_DATE CURRENT_TIME CURRENT_TIMESTAMP RETURNING GENERATED ALWAYS STORED VIRTUAL REGEXP TRUE FALSE NULLS FIRST LAST
        """;
    const string SqliteWords = """
        PRAGMA VACUUM ATTACH DETACH DATABASE REINDEX AUTOINCREMENT WITHOUT ROWID STRICT GLOB MATCH CONFLICT DO NOTHING ABORT FAIL IGNORE
        DEFERRED IMMEDIATE EXCLUSIVE INSTEAD OF QUERY PLAN FULL FILTER INDEXED ISNULL NOTNULL MATERIALIZED TEMP GROUPS EXCLUDE TIES OTHERS RAISE
        """;
    const string MariaWords = """
        SHOW DATABASES TABLES COLUMNS USE DATABASE SCHEMA DESCRIBE TRUNCATE AUTO_INCREMENT ENGINE CHARSET CHARACTER COMMENT MODIFY CHANGE
        DUPLICATE IGNORE DELIMITER PROCEDURE FUNCTION EVENT CALL DECLARE RETURN RETURNS HANDLER CURSOR FETCH OPEN CLOSE LOOP WHILE REPEAT UNTIL
        LEAVE ITERATE ELSEIF START LOCK UNLOCK SHARE MODE STRAIGHT_JOIN FORCE GRANT REVOKE PRIVILEGES USER IDENTIFIED FLUSH KILL PROCESSLIST
        STATUS VARIABLES GLOBAL SESSION FULLTEXT SPATIAL SEPARATOR INTERVAL DIV MOD XOR RLIKE LOAD DATA INFILE FIELDS TERMINATED ENCLOSED LINES
        SEQUENCE SYSTEM VERSIONING SYSTEM_TIME DETERMINISTIC READS SQL OPTIMIZE FORMAT FULL ROLLUP MATCH AGAINST BOOLEAN BINARY SOUNDS NOWAIT SKIP LOCKED
        """;
    const string ReservedCommon = """
        SELECT FROM WHERE GROUP BY HAVING ORDER LIMIT DISTINCT ALL AS JOIN INNER LEFT RIGHT CROSS OUTER NATURAL ON USING UNION INTERSECT EXCEPT
        WITH RECURSIVE INSERT INTO VALUES UPDATE SET DELETE CREATE TABLE INDEX TRIGGER DROP ALTER ADD COLUMN RENAME TO PRIMARY KEY FOREIGN REFERENCES
        UNIQUE CHECK DEFAULT CONSTRAINT NOT NULL AND OR IN IS LIKE BETWEEN EXISTS CASE WHEN THEN ELSE END ASC DESC IF REPLACE COLLATE EXPLAIN OVER
        PARTITION ROWS RANGE CASCADE RESTRICT BEFORE FOR EACH CURRENT_DATE CURRENT_TIME CURRENT_TIMESTAMP WINDOW RETURNING OFFSET FETCH MATCH REGEXP CURRENT
        """;
    const string ReservedSqlite = """
        TRANSACTION COMMIT ROLLBACK BEGIN ABORT ACTION AFTER ANALYZE ATTACH AUTOINCREMENT CAST CONFLICT DATABASE DEFERRABLE DEFERRED DETACH DO ESCAPE
        EXCLUSIVE FAIL FILTER FIRST FOLLOWING FULL GENERATED GLOB GROUPS IGNORE IMMEDIATE INDEXED INITIALLY INSTEAD ISNULL LAST MATERIALIZED NO NOTHING
        NOTNULL NULLS OF PLAN PRAGMA PRECEDING QUERY RAISE REINDEX RELEASE ROW SAVEPOINT TEMP TEMPORARY TIES UNBOUNDED VACUUM VIEW VIRTUAL WITHOUT ALWAYS
        """;
    const string ReservedMaria = """
        ANALYZE ASENSITIVE BIGINT BINARY BLOB BOTH CALL CHANGE CHAR CHARACTER CONDITION CONTINUE CONVERT CURRENT_ROLE CURRENT_USER CURSOR DATABASE DATABASES
        DECIMAL DECLARE DELAYED DESCRIBE DETERMINISTIC DISTINCTROW DIV DOUBLE DUAL ELSEIF ENCLOSED ESCAPED EXIT FALSE FLOAT FORCE FULLTEXT GRANT
        HIGH_PRIORITY IGNORE INFILE INOUT INT INTEGER INTERVAL ITERATE KEYS KILL LEADING LEAVE LINES LOAD LOCALTIME LOCK LONG LONGBLOB LONGTEXT LOOP
        LOW_PRIORITY MEDIUMBLOB MEDIUMINT MEDIUMTEXT MOD MODIFIES NUMERIC OPTIMIZE OPTION OPTIONALLY OUT OUTFILE PRECISION PROCEDURE READ READS REAL
        RELEASE REPEAT REQUIRE RETURN REVOKE RLIKE ROW_NUMBER SCHEMA SCHEMAS SEPARATOR SHOW SIGNAL SMALLINT SPATIAL SQL STARTING STRAIGHT_JOIN TERMINATED
        TINYBLOB TINYINT TINYTEXT TRAILING TRUE UNDO UNLOCK UNSIGNED USAGE USE UTC_DATE UTC_TIME UTC_TIMESTAMP VARBINARY VARCHAR VARYING WHILE WRITE XOR ZEROFILL
        """;
    const string SqliteTypes = "INTEGER TEXT REAL NUMERIC BLOB ANY";
    const string MariaTypes = """
        TINYINT SMALLINT MEDIUMINT INT BIGINT DECIMAL FLOAT DOUBLE BIT BOOLEAN DATE DATETIME TIMESTAMP TIME YEAR CHAR VARCHAR BINARY VARBINARY
        TINYTEXT TEXT MEDIUMTEXT LONGTEXT TINYBLOB BLOB MEDIUMBLOB LONGBLOB ENUM SET JSON UUID INET4 INET6 GEOMETRY POINT UNSIGNED
        """;

    const string CommonFunctions = """
        # Aggregate
        COUNT(*) ~ Number of rows. COUNT(x) counts only rows where x is not NULL.
        SUM(x) ~ Sum of the non-NULL values. NULL when there are none.
        AVG(x) ~ Average of the non-NULL values.
        MIN(x) ~ Smallest value.
        MAX(x) ~ Largest value.
        # Text
        LOWER(text) ~ Text in lower case.
        UPPER(text) ~ Text in upper case.
        TRIM(text) ~ Text without leading and trailing spaces.
        LTRIM(text) ~ Text without leading spaces.
        RTRIM(text) ~ Text without trailing spaces.
        REPLACE(text, from, to) ~ Replaces every occurrence of from with to.
        SUBSTR(text, start, length) ~ Part of a text. The first character is number 1; a negative start counts from the end.
        INSTR(text, part) ~ Position of the first match, or 0 if there is none.
        HEX(x) ~ Hexadecimal form of the value.
        # Number
        ABS(x) ~ Absolute value.
        ROUND(x, digits) ~ Rounds to the given number of decimals.
        CEIL(x) ~ Rounds up to a whole number.
        FLOOR(x) ~ Rounds down to a whole number.
        POWER(x, y) ~ x raised to the power y.
        SQRT(x) ~ Square root.
        SIGN(x) ~ -1, 0 or 1.
        # Conditional
        COALESCE(a, b, ...) ~ The first argument that is not NULL.
        IFNULL(a, b) ~ a, or b when a is NULL.
        NULLIF(a, b) ~ NULL when a equals b, otherwise a.
        # Window
        ROW_NUMBER() ~ Row number within the partition. Use with OVER (ORDER BY ...).
        RANK() ~ Rank with gaps after ties. Use with OVER.
        DENSE_RANK() ~ Rank without gaps. Use with OVER.
        NTILE(n) ~ Splits the partition into n groups of near-equal size.
        LAG(x, offset, default) ~ Value from an earlier row in the partition.
        LEAD(x, offset, default) ~ Value from a later row in the partition.
        FIRST_VALUE(x) ~ First value in the window frame.
        LAST_VALUE(x) ~ Last value in the window frame. Mind the default frame, which ends at the current row.
        """;
    const string SqliteFunctions = """
        # Aggregate
        GROUP_CONCAT(x, separator) ~ Joins the values of a group into one text.
        TOTAL(x) ~ Like SUM, but returns 0.0 instead of NULL for no rows.
        # Text
        LENGTH(text) ~ Number of characters, or bytes for a BLOB.
        PRINTF(format, ...) ~ Formatted text, for example PRINTF('%.2f', x). FORMAT is the same function.
        CHAR(code, ...) ~ Text made from Unicode code points.
        UNICODE(text) ~ Code point of the first character.
        QUOTE(x) ~ The value as an SQL literal.
        # Date and time
        DATE(value, modifier, ...) ~ Date as YYYY-MM-DD, for example DATE('now', '-7 days').
        TIME(value, modifier, ...) ~ Time as HH:MM:SS.
        DATETIME(value, modifier, ...) ~ Date and time, for example DATETIME('now', 'localtime').
        JULIANDAY(value, modifier, ...) ~ Julian day number. Subtract two of them to get days between.
        UNIXEPOCH(value, modifier, ...) ~ Seconds since 1970-01-01.
        STRFTIME(format, value, modifier, ...) ~ Custom date format, for example STRFTIME('%Y-%m', order_date).
        # Conditional
        IIF(test, a, b) ~ a when test is true, otherwise b.
        TYPEOF(x) ~ Storage class: null, integer, real, text or blob.
        # JSON
        JSON(text) ~ Checks and minifies JSON.
        JSON_EXTRACT(json, path, ...) ~ Reads a value, for example JSON_EXTRACT(data, '$.name'). The ->> operator does the same.
        JSON_OBJECT(key, value, ...) ~ Builds a JSON object.
        JSON_ARRAY(value, ...) ~ Builds a JSON array.
        JSON_SET(json, path, value, ...) ~ Sets values, adding them when missing.
        JSON_GROUP_ARRAY(x) ~ Aggregates values into a JSON array.
        JSON_GROUP_OBJECT(key, value) ~ Aggregates pairs into a JSON object.
        JSON_EACH(json) ~ Table-valued function: one row for each element.
        JSON_VALID(text) ~ 1 when the text is valid JSON.
        # System
        LAST_INSERT_ROWID() ~ rowid of the last insert on this connection.
        CHANGES() ~ Rows changed by the last statement.
        RANDOM() ~ Random 64-bit integer.
        RANDOMBLOB(n) ~ n random bytes.
        SQLITE_VERSION() ~ Version of the SQLite engine.
        """;
    const string MariaFunctions = """
        # Aggregate
        GROUP_CONCAT(x ORDER BY y SEPARATOR ',') ~ Joins the values of a group. Cut at group_concat_max_len bytes.
        STDDEV(x) ~ Population standard deviation.
        VARIANCE(x) ~ Population variance.
        # Text
        CONCAT(a, b, ...) ~ Joins texts. NULL when any argument is NULL.
        CONCAT_WS(separator, a, b, ...) ~ Joins texts with a separator and skips NULL values.
        CHAR_LENGTH(text) ~ Number of characters.
        LENGTH(text) ~ Number of bytes. Use CHAR_LENGTH for characters.
        LEFT(text, n) ~ The first n characters.
        RIGHT(text, n) ~ The last n characters.
        LPAD(text, length, pad) ~ Pads on the left to a fixed length.
        RPAD(text, length, pad) ~ Pads on the right to a fixed length.
        LOCATE(part, text, start) ~ Position of part in text, or 0.
        SUBSTRING_INDEX(text, separator, count) ~ Text before the given number of separators. Negative counts from the right.
        REVERSE(text) ~ Text backwards.
        REPEAT(text, n) ~ Text repeated n times.
        FIELD(x, a, b, ...) ~ Position of x in the list. Handy in ORDER BY.
        FIND_IN_SET(x, list) ~ Position of x in a comma-separated text.
        FORMAT(x, digits, locale) ~ Number with thousands separators, for example FORMAT(1234.5, 2, 'da_DK').
        REGEXP_REPLACE(text, pattern, replacement) ~ Replaces regular expression matches.
        REGEXP_SUBSTR(text, pattern) ~ The first regular expression match.
        # Number
        MOD(x, y) ~ Remainder of a division.
        TRUNCATE(x, digits) ~ Cuts off decimals without rounding.
        RAND() ~ Random number from 0 up to 1.
        GREATEST(a, b, ...) ~ The largest argument.
        LEAST(a, b, ...) ~ The smallest argument.
        # Date and time
        NOW() ~ Current date and time.
        CURDATE() ~ Current date.
        CURTIME() ~ Current time.
        UTC_TIMESTAMP() ~ Current date and time in UTC.
        DATE(value) ~ The date part.
        TIME(value) ~ The time part.
        YEAR(date) ~ Year.
        MONTH(date) ~ Month, 1 to 12.
        DAY(date) ~ Day of the month.
        WEEK(date, mode) ~ Week number. Mode 3 gives ISO weeks.
        WEEKDAY(date) ~ Day of the week, where Monday is 0.
        DAYNAME(date) ~ Name of the day.
        LAST_DAY(date) ~ Last day of the month.
        DATE_ADD(date, INTERVAL n unit) ~ Adds time, for example DATE_ADD(d, INTERVAL 1 MONTH).
        DATE_SUB(date, INTERVAL n unit) ~ Subtracts time.
        DATEDIFF(a, b) ~ Whole days from b to a.
        TIMESTAMPDIFF(unit, a, b) ~ Whole units from a to b, for example TIMESTAMPDIFF(YEAR, born, CURDATE()).
        DATE_FORMAT(date, format) ~ Custom format, for example DATE_FORMAT(d, '%Y-%m').
        STR_TO_DATE(text, format) ~ Text to date, for example STR_TO_DATE('31-12-2026', '%d-%m-%Y').
        UNIX_TIMESTAMP(date) ~ Seconds since 1970-01-01 UTC.
        FROM_UNIXTIME(seconds) ~ Date and time from a Unix timestamp.
        # Conditional
        IF(test, a, b) ~ a when test is true, otherwise b.
        CONVERT(x, type) ~ Converts to another type.
        # JSON
        JSON_VALUE(json, path) ~ Reads one scalar as text, for example JSON_VALUE(data, '$.name').
        JSON_QUERY(json, path) ~ Reads an object or array.
        JSON_EXTRACT(json, path, ...) ~ Reads a value. Text keeps its double quotes.
        JSON_OBJECT(key, value, ...) ~ Builds a JSON object.
        JSON_ARRAY(value, ...) ~ Builds a JSON array.
        JSON_SET(json, path, value, ...) ~ Sets values, adding them when missing.
        JSON_ARRAYAGG(x) ~ Aggregates values into a JSON array.
        JSON_OBJECTAGG(key, value) ~ Aggregates pairs into a JSON object.
        JSON_VALID(text) ~ 1 when the text is valid JSON.
        # System
        LAST_INSERT_ID() ~ The last AUTO_INCREMENT value on this connection.
        ROW_COUNT() ~ Rows changed by the last statement.
        FOUND_ROWS() ~ Rows found by the last SELECT.
        DATABASE() ~ Current database.
        VERSION() ~ Server version.
        CURRENT_USER() ~ Account used for permission checks.
        CONNECTION_ID() ~ Id of this connection.
        UUID() ~ A new UUID.
        SLEEP(seconds) ~ Waits, then returns 0.
        """;
}
