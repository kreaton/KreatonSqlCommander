# Views, triggers and routines

## View

A stored query that is used like a table.

```sql
CREATE VIEW active_products AS
SELECT id, name, price FROM products WHERE stock > 0;
```

```sql
SELECT * FROM active_products;
```

## Trigger

Runs by itself when rows change. `NEW` is the row after the change and `OLD` the row before it.

```sql
CREATE TABLE price_log (product_id INTEGER, old_price DECIMAL(10,2), new_price DECIMAL(10,2), changed_at TEXT);

CREATE TRIGGER log_price AFTER UPDATE OF price ON products
WHEN OLD.price <> NEW.price
BEGIN
    INSERT INTO price_log VALUES (NEW.id, OLD.price, NEW.price, DATETIME('now'));
END;

UPDATE products SET price = 95 WHERE id = 1;
SELECT * FROM price_log;
```

## Stored procedures

SQLite has none. Put the logic in your program, or use views and triggers.
