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

`LAST_INSERT_ROWID()` gives the latest id on this connection.

## Upsert

```sql
INSERT INTO categories (id, name) VALUES (1, 'Coffee beans')
ON CONFLICT (id) DO UPDATE SET name = excluded.name;
```

`ON CONFLICT DO NOTHING` skips rows that already exist.

`REPLACE INTO` deletes the old row and inserts a new one. Columns you leave out lose their values, and rows in other tables may be deleted by `ON DELETE CASCADE`.

## UPDATE

```sql
UPDATE products SET price = price * 1.10 WHERE category_id = 2;
```

Using values from another table:

```sql
UPDATE products SET name = k.name || ': ' || products.name
FROM categories k
WHERE k.id = products.category_id;
```

## DELETE

```sql
DELETE FROM order_items WHERE quantity > 100;
```

> Without `WHERE`, every row is changed or deleted. Kreaton SQL Commander asks before it runs such a statement. Run the same `WHERE` in a `SELECT` first to see which rows it hits.
