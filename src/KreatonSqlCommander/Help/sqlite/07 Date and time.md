# Date and time

Dates are text in the form `YYYY-MM-DD`. The functions read that text and apply changes from left to right.

```sql
SELECT DATE('now'), DATETIME('now', 'localtime'), TIME('now');
SELECT DATE('2026-01-31', '+1 month'), DATE('2026-05-17', 'start of month'), DATE('2026-05-17', 'weekday 1');
```

`'now'` is UTC. Add `'localtime'` for the time on this computer.

## Formats for STRFTIME

| Code | Gives | Code | Gives |
|---|---|---|---|
| `%Y` | Year | `%H` | Hour |
| `%m` | Month 01-12 | `%M` | Minute |
| `%d` | Day 01-31 | `%S` | Second |
| `%w` | Weekday, Sunday is 0 | `%j` | Day of the year |
| `%V` | ISO week (3.46 and later) | `%s` | Unix seconds |

```sql
SELECT STRFTIME('%Y-%m', order_date) AS month, COUNT(*) AS orders
FROM orders
GROUP BY month;
```

## Differences

```sql
SELECT JULIANDAY('2026-12-24') - JULIANDAY('2026-12-01') AS days,
       UNIXEPOCH('2026-01-01 12:00') - UNIXEPOCH('2026-01-01 11:30') AS seconds;
```

## Filter on a period

Compare the column itself. Then an index on the column can be used, which is not the case when the column is inside a function.

```sql
SELECT * FROM orders
WHERE order_date >= '2026-03-01' AND order_date < '2026-04-01';
```

The end date is not included. That also works for columns with a time of day.
