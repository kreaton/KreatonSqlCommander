-- Changing data. Everything here is inside a transaction and is undone at the end.
BEGIN;

-- Insert several rows
INSERT INTO categories (name) VALUES ('Chocolate'), ('Books');

-- Insert the result of a query
INSERT INTO customers (name, city, created_at)
SELECT name, 'Aarhus', DATE('now') FROM employees WHERE title = 'Sales';

-- Update with a condition
UPDATE products SET price = ROUND(price * 1.05, 2) WHERE category_id = 1;

-- Update from another table
UPDATE products SET stock = products.stock - s.sold
FROM (SELECT product_id, SUM(quantity) AS sold FROM order_items GROUP BY product_id) s
WHERE s.product_id = products.id AND products.stock >= s.sold;

-- Upsert: insert, or update when the row already exists
INSERT INTO categories (id, name) VALUES (2, 'Tea and infusions')
ON CONFLICT (id) DO UPDATE SET name = excluded.name;

-- Delete with a condition
DELETE FROM orders WHERE status = 'returned';

SELECT * FROM categories ORDER BY id;

-- Undo everything. Use COMMIT instead to keep the changes.
ROLLBACK;
