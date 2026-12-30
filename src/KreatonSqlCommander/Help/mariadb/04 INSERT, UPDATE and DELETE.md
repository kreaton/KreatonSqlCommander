# INSERT, UPDATE and DELETE

## INSERT

```sql
INSERT INTO customers (name, email, city, created_at)
VALUES ('Hanne Krogh', 'hanne@example.com', 'Odense', '2026-05-01');
```

`RETURNING` gives back the new rows, including the generated id.

```sql
INSERT INTO categories (name) VALUES ('Mugs') RETURNING id, name;
```

`LAST_INSERT_ID()` gives the latest id on this connection. After an insert of several rows it is the first one.

## Upsert

```sql
INSERT INTO categories (id, name) VALUES (1, 'Coffee beans')
ON DUPLICATE KEY UPDATE name = VALUES(name);
```

`INSERT IGNORE` skips rows that already exist, but it also turns other errors into warnings.

`REPLACE INTO` deletes the old row and inserts a new one. Columns you leave out lose their values, and rows in other tables may be deleted by `ON DELETE CASCADE`.

## UPDATE

```sql
UPDATE products SET price = price * 1.10 WHERE category_id = 2;
```

Using values from another table:

```sql
UPDATE products p
JOIN categories k ON k.id = p.category_id
SET p.name = CONCAT(k.name, ': ', p.name);
```

## DELETE

```sql
DELETE FROM order_items WHERE quantity > 100;
```

```sql
DELETE o FROM orders o
JOIN customers c ON c.id = o.customer_id
WHERE c.country = 'DE';
```

> Without `WHERE`, every row is changed or deleted. Kreaton SQL Commander asks before it runs such a statement. Run the same `WHERE` in a `SELECT` first to see which rows it hits.
