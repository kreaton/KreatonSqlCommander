# Data types

SQLite stores the type with each value, not with the column. A column type is only a preference, called affinity. An `INTEGER` column can therefore hold text, unless the table is `STRICT`.

| Stored as | For |
|---|---|
| `INTEGER` | Whole numbers up to 64 bits |
| `REAL` | Decimal numbers (floating point) |
| `TEXT` | Text in Unicode |
| `BLOB` | Bytes, stored as they are |
| `NULL` | Missing value |

## Which affinity a column gets

| Type name contains | Affinity |
|---|---|
| `INT` | INTEGER |
| `CHAR`, `CLOB`, `TEXT` | TEXT |
| `BLOB`, or no type | BLOB |
| `REAL`, `FLOA`, `DOUB` | REAL |
| Anything else, such as `DECIMAL` or `DATE` | NUMERIC |

```sql
SELECT TYPEOF(1), TYPEOF(1.5), TYPEOF('1'), TYPEOF(x'01'), TYPEOF(NULL);
```

## Things to know

- **Dates** have no type of their own. Store them as text, `YYYY-MM-DD` or `YYYY-MM-DD HH:MM:SS`. They then sort correctly and work with the date functions.
- **Booleans** are 0 and 1. `TRUE` and `FALSE` are other names for these.
- **Money**: `DECIMAL(10,2)` is stored as floating point. Store whole cents as `INTEGER` when every cent must add up.
- **Length** in `VARCHAR(80)` is not checked. Use `CHECK (LENGTH(name) <= 80)`.
- **Division** of two integers gives an integer: `5 / 2` is 2. Write `5 / 2.0`.

```sql
SELECT 5 / 2 AS whole, 5 / 2.0 AS exact, CAST('42' AS INTEGER) + 1 AS from_text;
```
