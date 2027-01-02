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

> MariaDB only complains about a column missing from `GROUP BY` when the mode `ONLY_FULL_GROUP_BY` is on. It is off by default, and you then get a value from some row in the group.

## WITH ROLLUP

Adds a row with the grand total.

```sql
SELECT country, COUNT(*) AS customers
FROM customers
GROUP BY country WITH ROLLUP;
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
