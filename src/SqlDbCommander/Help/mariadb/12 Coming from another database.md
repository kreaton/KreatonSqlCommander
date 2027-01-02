# Coming from another database

| In SQL Server or SQLite | In MariaDB |
|---|---|
| `SELECT TOP 10 *` | `SELECT * ... LIMIT 10` |
| `GETDATE()`, `DATETIME('now')` | `NOW()` |
| `ISNULL(a, b)` | `IFNULL(a, b)` or `COALESCE(a, b)` |
| `a + b` or `a \|\| b` for text | `CONCAT(a, b)`. By default `\|\|` means OR |
| `IDENTITY` | `AUTO_INCREMENT` |
| `[name]`, `"name"` | `` `name` `` |
| `ON CONFLICT DO UPDATE` | `ON DUPLICATE KEY UPDATE` |
| `STRFTIME('%Y-%m', d)` | `DATE_FORMAT(d, '%Y-%m')` |
| `sp_help 't'`, `PRAGMA table_info(t)` | `DESCRIBE t` |
| `FULL JOIN` | `LEFT JOIN` + `UNION ALL` + `RIGHT JOIN` |
