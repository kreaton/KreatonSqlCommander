# Transactions

A transaction makes several changes take effect together, or not at all.

```sql
START TRANSACTION;
UPDATE products SET stock = stock - 1 WHERE id = 1;
INSERT INTO order_items (order_id, product_id, quantity, unit_price) VALUES (9, 7, 1, 149);
COMMIT;
```

Use `ROLLBACK` instead of `COMMIT` to undo. Without `BEGIN`, each statement is saved at once.

> Every query tab has its own connection. A transaction that you start in one tab is not visible in other tabs until `COMMIT`. If you close the tab first, the changes are rolled back.

## Savepoints

```sql
START TRANSACTION;
DELETE FROM order_items WHERE order_id = 1;
SAVEPOINT before_more;
DELETE FROM order_items WHERE order_id = 2;
ROLLBACK TO before_more;
ROLLBACK;
```

## Things to know

- `CREATE`, `ALTER`, `DROP` and `TRUNCATE` commit at once and cannot be rolled back.
- Only InnoDB tables take part in transactions.
- `SELECT ... FOR UPDATE` locks the rows that you read until the transaction ends.
- The default isolation level is `REPEATABLE READ`: the same `SELECT` gives the same rows throughout the transaction.
