# Views, triggers and routines

## View

A stored query that is used like a table.

```sql
CREATE VIEW active_products AS
SELECT id, name, price FROM products WHERE stock > 0;
```

`CREATE OR REPLACE VIEW` changes an existing view.

```sql
SELECT * FROM active_products;
```

## Trigger

Runs by itself when rows change. `NEW` is the row after the change and `OLD` the row before it.

```sql
CREATE TABLE price_log (product_id INTEGER, old_price DECIMAL(10,2), new_price DECIMAL(10,2), changed_at TEXT);

DELIMITER $$
CREATE TRIGGER log_price AFTER UPDATE ON products
FOR EACH ROW
BEGIN
    IF OLD.price <> NEW.price THEN
        INSERT INTO price_log VALUES (NEW.id, OLD.price, NEW.price, NOW());
    END IF;
END$$
DELIMITER ;

UPDATE products SET price = 95 WHERE id = 1;
SELECT * FROM price_log;
```

## Procedure

```sql
DELIMITER $$
CREATE PROCEDURE orders_for(IN p_customer INT)
BEGIN
    SELECT id, order_date, status FROM orders WHERE customer_id = p_customer;
END$$
DELIMITER ;

CALL orders_for(1);
```

## Function

```sql
CREATE FUNCTION with_vat(p DECIMAL(10,2)) RETURNS DECIMAL(10,2) DETERMINISTIC
RETURN ROUND(p * 1.25, 2);

SELECT name, with_vat(price) FROM products;
```

> `DELIMITER` is optional here. The editor recognises `BEGIN ... END` and keeps the body together. Scripts from other tools that use `DELIMITER` also work.
