# Grouping and window functions

## GROUP BY

One output row for each group. Every selected column must be in `GROUP BY` or inside an aggregate function.

```sql
SELECT country, COUNT(*) AS customers
FROM customers
GROUP BY country
HAVING COUNT(*) > 1;
```

`WHERE` filters rows before grouping. `HAVING` filters groups afterwards.

> SQLite does not complain when a column is missing from `GROUP BY`. It picks the value from some row in the group.

## FILTER

Counts only some of the rows in each group.

```sql
SELECT customer_id,
       COUNT(*) AS orders,
       COUNT(*) FILTER (WHERE status = 'shipped') AS shipped
FROM orders
GROUP BY customer_id;
```

## Window functions

A window function looks at other rows but keeps every row in the output.

```sql
SELECT order_id, customer_id, total,
       SUM(total) OVER (PARTITION BY customer_id ORDER BY order_date) AS running_total,
       ROW_NUMBER() OVER (PARTITION BY customer_id ORDER BY order_date) AS order_number
FROM order_totals;
```

- `PARTITION BY` starts over for each value.
- `ORDER BY` inside `OVER` sets the order of the calculation, not of the output.
- With `ORDER BY`, the frame ends at the current row. Add `ROWS BETWEEN UNBOUNDED PRECEDING AND UNBOUNDED FOLLOWING` to use the whole partition, for example with `LAST_VALUE`.
- Window functions cannot stand in `WHERE`. Put the query in a CTE and filter outside it.
