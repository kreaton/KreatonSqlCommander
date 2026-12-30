# Tables and indexes

## CREATE TABLE

```sql
CREATE TABLE suppliers (
    id       INT AUTO_INCREMENT PRIMARY KEY,
    name     VARCHAR(80) NOT NULL,
    email    VARCHAR(120) UNIQUE,
    country  CHAR(2) NOT NULL DEFAULT 'DK',
    rating   INTEGER CHECK (rating BETWEEN 1 AND 5)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
```

- Use the character set `utf8mb4`. The older `utf8` cannot store every character.
- InnoDB is needed for foreign keys and transactions.

A table from a query:

```sql
CREATE TABLE danish_customers AS
SELECT id, name, city FROM customers WHERE country = 'DK';
```

Keys, defaults and indexes are not copied.
Use `CREATE TABLE copy LIKE original` to copy the structure with its indexes.

## Foreign keys

```sql
CREATE TABLE reviews (
    id           INT AUTO_INCREMENT PRIMARY KEY,
    product_id   INT NOT NULL,
    stars        INT NOT NULL,
    CONSTRAINT fk_reviews_product FOREIGN KEY (product_id) REFERENCES products(id) ON DELETE CASCADE
);
```

`ON DELETE` can be `RESTRICT` (default), `CASCADE` or `SET NULL`. Both columns must have the same type.

## ALTER TABLE

```sql
ALTER TABLE customers ADD COLUMN phone VARCHAR(30);
ALTER TABLE customers MODIFY COLUMN phone VARCHAR(50);
ALTER TABLE customers CHANGE COLUMN phone mobile VARCHAR(50);
ALTER TABLE customers DROP COLUMN mobile;
```

`MODIFY` must repeat the whole definition. Leaving out `NOT NULL` or `DEFAULT` removes them.

## Indexes

```sql
CREATE INDEX ix_orders_date ON orders (order_date);
CREATE UNIQUE INDEX ux_products_name ON products (name);
```

- Index columns used in `WHERE`, `JOIN` and `ORDER BY`.
- An index on `(a, b)` also helps a filter on `a`, but not a filter on `b` alone.
- Every index makes inserts and updates a little slower.
- Press `Ctrl+L` to see whether a query uses an index.
