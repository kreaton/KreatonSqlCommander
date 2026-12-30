# Tables and indexes

## CREATE TABLE

```sql
CREATE TABLE suppliers (
    id       INTEGER PRIMARY KEY,
    name     VARCHAR(80) NOT NULL,
    email    VARCHAR(120) UNIQUE,
    country  CHAR(2) NOT NULL DEFAULT 'DK',
    rating   INTEGER CHECK (rating BETWEEN 1 AND 5)
);
```

- `INTEGER PRIMARY KEY` numbers rows by itself. `AUTOINCREMENT` is only needed when a deleted id must never be used again.
- Add `STRICT` after the closing parenthesis to make SQLite enforce the column types. A strict table accepts only `INT`, `INTEGER`, `REAL`, `TEXT`, `BLOB` and `ANY`.

A table from a query:

```sql
CREATE TABLE danish_customers AS
SELECT id, name, city FROM customers WHERE country = 'DK';
```

Keys, defaults and indexes are not copied.

## Foreign keys

```sql
CREATE TABLE reviews (
    id           INTEGER PRIMARY KEY,
    product_id   INTEGER NOT NULL REFERENCES products(id) ON DELETE CASCADE,
    stars        INTEGER NOT NULL
);
```

SQLite only checks foreign keys when `PRAGMA foreign_keys = ON` is set on the connection. This program always turns it on. Other programs may not.

## ALTER TABLE

```sql
ALTER TABLE customers ADD COLUMN phone VARCHAR(30);
ALTER TABLE customers RENAME COLUMN phone TO mobile;
ALTER TABLE customers DROP COLUMN mobile;
```

SQLite cannot change the type of a column. Create a new table, copy the data, drop the old table and rename the new one.

## Indexes

```sql
CREATE INDEX ix_orders_date ON orders (order_date);
CREATE UNIQUE INDEX ux_products_name ON products (name);
```

- Index columns used in `WHERE`, `JOIN` and `ORDER BY`.
- An index on `(a, b)` also helps a filter on `a`, but not a filter on `b` alone.
- Every index makes inserts and updates a little slower.
- A partial index covers only some rows: `CREATE INDEX ix ON orders (order_date) WHERE status = 'new'`.
- Press `Ctrl+L` to see whether a query uses an index.
