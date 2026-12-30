# Transactions

A transaction makes several changes take effect together, or not at all.

```sql
BEGIN;
UPDATE products SET stock = stock - 1 WHERE id = 1;
INSERT INTO order_items (order_id, product_id, quantity, unit_price) VALUES (9, 7, 1, 149);
COMMIT;
```

Use `ROLLBACK` instead of `COMMIT` to undo. Without `BEGIN`, each statement is saved at once.

> Every query tab has its own connection. A transaction that you start in one tab is not visible in other tabs until `COMMIT`. If you close the tab first, the changes are rolled back.

## Savepoints

```sql
BEGIN;
DELETE FROM order_items WHERE order_id = 1;
SAVEPOINT before_more;
DELETE FROM order_items WHERE order_id = 2;
ROLLBACK TO before_more;
ROLLBACK;
```

## Locking

Only one connection can write at a time. Others wait and may get `database is locked`.

- Use `BEGIN IMMEDIATE` when the transaction is going to write.
- `PRAGMA journal_mode = WAL` lets others read while one is writing. The setting is stored in the file.
