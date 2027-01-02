# Date and time

```sql
SELECT NOW(), CURDATE(), CURTIME(), UTC_TIMESTAMP();
SELECT NOW() + INTERVAL 1 MONTH, NOW() - INTERVAL 90 MINUTE, LAST_DAY(NOW());
```

Units for `INTERVAL`: `SECOND`, `MINUTE`, `HOUR`, `DAY`, `WEEK`, `MONTH`, `QUARTER`, `YEAR`.

## Formats for DATE_FORMAT and STR_TO_DATE

| Code | Gives | Code | Gives |
|---|---|---|---|
| `%Y` | Year | `%H` | Hour 00-23 |
| `%m` | Month 01-12 | `%i` | Minute |
| `%d` | Day 01-31 | `%s` | Second |
| `%M` | Name of month | `%W` | Name of weekday |
| `%v` | ISO week, use with `%x` | `%x` | Year of the ISO week |

```sql
SELECT DATE_FORMAT(order_date, '%Y-%m') AS month, COUNT(*) AS orders
FROM orders
GROUP BY month;
SELECT STR_TO_DATE('24-12-2026', '%d-%m-%Y') AS a_date;
```

## Differences

```sql
SELECT DATEDIFF('2026-12-24', '2026-12-01') AS days,
       TIMESTAMPDIFF(HOUR, '2026-01-01 08:00', '2026-01-02 09:30') AS hours;
```

## Filter on a period

Compare the column itself. Then an index on the column can be used, which is not the case when the column is inside a function.

```sql
SELECT * FROM orders
WHERE order_date >= '2026-03-01' AND order_date < '2026-04-01';
```

The end date is not included. That also works for columns with a time of day.
