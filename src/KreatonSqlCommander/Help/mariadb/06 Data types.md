# Data types

## Numbers

| Type | For |
|---|---|
| `TINYINT` | -128 to 127. `BOOLEAN` is another name for `TINYINT(1)` |
| `INT` | Up to about 2.1 billion |
| `BIGINT` | Up to about 9.2 × 10^18 |
| `DECIMAL(10,2)` | Exact decimals. Use it for money |
| `DOUBLE` | Floating point, for measurements |

Add `UNSIGNED` for only positive numbers and twice the upper limit.

## Text and bytes

| Type | For |
|---|---|
| `VARCHAR(n)` | Text up to n characters |
| `TEXT` | Up to 64 KB |
| `LONGTEXT` | Up to 4 GB |
| `ENUM('a','b')` | One of a fixed list |
| `JSON` | Text that is checked to be valid JSON |
| `UUID` | 128-bit identifier (10.7 and later) |
| `BLOB`, `VARBINARY(n)` | Bytes |

## Date and time

| Type | For |
|---|---|
| `DATE` | Date |
| `DATETIME` | Date and time as written |
| `TIMESTAMP` | A moment, converted between UTC and the session time zone |
| `TIME` | Time or length of time, up to 838 hours |

Add `(6)` for microseconds: `DATETIME(6)`.

```sql
SELECT CAST('42' AS INT) + 1 AS number, CAST('2026-05-17' AS DATE) AS a_date, 5 / 2 AS exact, 5 DIV 2 AS whole;
```
