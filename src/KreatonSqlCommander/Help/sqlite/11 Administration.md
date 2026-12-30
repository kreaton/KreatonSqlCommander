# Administration

## Useful PRAGMAs

| Command | Use |
|---|---|
| `PRAGMA integrity_check` | Checks the file for damage |
| `PRAGMA foreign_key_check` | Finds rows with a broken foreign key |
| `PRAGMA journal_mode = WAL` | Better when several programs use the file |
| `PRAGMA user_version` | Your own version number for the schema |
| `PRAGMA optimize` | Updates statistics when needed |
| `VACUUM` | Rebuilds the file and frees unused space |

```sql
PRAGMA integrity_check;
ANALYZE;
```

## Backup

`VACUUM INTO 'C:\backup\shop.db'` writes a clean copy, also while the database is in use. Do not copy only the `.db` file while other programs write to it: recent changes may be in the `-wal` file beside it.

## Several files at once

```sql
ATTACH DATABASE ':memory:' AS extra;
CREATE TABLE extra.notes (text TEXT);
SELECT * FROM extra.notes;
DETACH DATABASE extra;
```

## Slow query

1. Press `Ctrl+L` to see the plan.
2. `SCAN orders` reads the whole table. `SEARCH orders USING INDEX` is what you want for large tables.
3. Add an index on the columns in `WHERE` and `JOIN`, and look at the plan again.
