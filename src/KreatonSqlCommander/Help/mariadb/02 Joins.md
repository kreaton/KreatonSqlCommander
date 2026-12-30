# Joins

A join combines rows from two tables.

| Join | Keeps |
|---|---|
| `INNER JOIN` | Rows with a match in both tables |
| `LEFT JOIN` | All rows from the left table, with `NULL` where the right has no match |
| `RIGHT JOIN` | All rows from the right table |
| `CROSS JOIN` | Every combination of rows |

```sql
SELECT o.id, c.name, o.order_date
FROM orders o
INNER JOIN customers c ON c.id = o.customer_id;
```

## Rows without a match

```sql
SELECT c.name
FROM customers c
LEFT JOIN orders o ON o.customer_id = c.id
WHERE o.id IS NULL;
```

## ON or WHERE

With `LEFT JOIN`, a condition on the right table belongs in `ON`. In `WHERE` it removes the rows without a match, and the join then acts like an `INNER JOIN`.

```sql
SELECT c.name, o.id
FROM customers c
LEFT JOIN orders o ON o.customer_id = c.id AND o.status = 'new';
```

## USING

When the column has the same name in both tables, `USING (order_id)` is shorter than `ON`.

```sql
SELECT t.total, i.product_id
FROM order_totals t
JOIN order_items i USING (order_id);
```

## FULL JOIN

MariaDB has no `FULL JOIN`. Combine two joins:

```sql
SELECT p.name, k.name AS category
FROM products p LEFT JOIN categories k ON k.id = p.category_id
UNION ALL
SELECT p.name, k.name
FROM products p RIGHT JOIN categories k ON k.id = p.category_id
WHERE p.id IS NULL;
```

## Rows counted twice

If a total is too high, a join probably matched several rows. An order with three lines appears three times. Add up in a CTE first, or use `COUNT(DISTINCT o.id)`.

> Type `JOIN` and a space in the editor: tables linked by a foreign key are suggested with the finished `ON` condition.
