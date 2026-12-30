# SELECT

`SELECT` reads rows. The clauses are written in this order:

```text
WITH ... SELECT columns FROM table JOIN ... WHERE ... GROUP BY ... HAVING ... ORDER BY ... LIMIT ... OFFSET ...
```

```sql
SELECT name, price
FROM products
WHERE stock > 0
ORDER BY price DESC
LIMIT 5;
```

## WHERE

| Condition | Meaning |
|---|---|
| `=` `<>` `<` `<=` `>` `>=` | Comparison |
| `BETWEEN a AND b` | From a to b, both included |
| `IN (a, b)` | One of the values |
| `LIKE 'A%'` | Text pattern: `%` is any text, `_` is one character |
| `GLOB 'A*'` | Case-sensitive pattern with `*` and `?` |
| `IS NULL`, `IS NOT NULL` | Missing or present value |

`NULL` means unknown. `x = NULL` is never true, so use `IS NULL`.

`LIKE` ignores case only for the letters A to Z. `Ø` and `ø` count as different.

## Names and text

- Text goes in single quotes: `'Aarhus'`. Write a quote inside text twice: `'it''s'`.
- Quote unusual names with double quotes: `"order"`. Square brackets and backticks also work.
- Watch out: SQLite reads `"abc"` as text when no column has that name. A misspelled quoted name then gives wrong results and no error.

## Combining results

```sql
SELECT city FROM customers WHERE country = 'DK'
UNION
SELECT city FROM customers WHERE country = 'SE';
```

`UNION` removes duplicates. `UNION ALL` keeps them and is faster. `INTERSECT` and `EXCEPT` also work.
