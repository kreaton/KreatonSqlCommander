# Coming from another database

| In SQL Server or MariaDB | In SQLite |
|---|---|
| `SELECT TOP 10 *` | `SELECT * ... LIMIT 10` |
| `GETDATE()`, `NOW()` | `DATETIME('now', 'localtime')` |
| `ISNULL(a, b)` | `IFNULL(a, b)` or `COALESCE(a, b)` |
| `a + b` or `CONCAT(a, b)` for text | `a \|\| b` |
| `IDENTITY`, `AUTO_INCREMENT` | `INTEGER PRIMARY KEY` |
| `DATEADD`, `DATE_ADD` | `DATE(d, '+1 day')` |
| `TRUNCATE TABLE t` | `DELETE FROM t` |
| `LEFT(s, 3)` | `SUBSTR(s, 1, 3)` |
| `YEAR(d)` | `STRFTIME('%Y', d)` |
| `SHOW TABLES` | `SELECT name FROM sqlite_master WHERE type = 'table'` |
| Stored procedures | Not available |
