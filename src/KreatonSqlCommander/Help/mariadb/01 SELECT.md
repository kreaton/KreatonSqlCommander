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
| `REGEXP '^A'` | Regular expression |
| `IS NULL`, `IS NOT NULL` | Missing or present value |

`NULL` means unknown. `x = NULL` is never true, so use `IS NULL`.

Whether `LIKE` and `=` ignore case is decided by the collation. Names that end in `_ci` ignore case, `_bin` does not.

## Names and text

- Text goes in single quotes: `'Aarhus'`. Write a quote inside text twice: `'it''s'`.
- Quote unusual names with backticks: `` `order` ``.
- Double quotes mean text, unless the `ANSI_QUOTES` mode is on.
- Backslash is an escape character: write `'C:\\temp'`.

## Combining results

```sql
SELECT city FROM customers WHERE country = 'DK'
UNION
SELECT city FROM customers WHERE country = 'SE';
```

`UNION` removes duplicates. `UNION ALL` keeps them and is faster. `INTERSECT` and `EXCEPT` also work.
