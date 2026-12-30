-- Changing data. Everything here is inside a transaction and is undone at the end.
START TRANSACTION;

-- Insert several rows
INSERT INTO categories (name) VALUES ('Chocolate'), ('Books');

-- Insert the result of a query
INSERT INTO customers (name, city, created_at)
SELECT name, 'Aarhus', CURDATE() FROM employees WHERE title = 'Sales';

-- Update with a condition
UPDATE products SET price = ROUND(price * 1.05, 2) WHERE category_id = 1;

-- Update from another table
UPDATE products p
JOIN (SELECT product_id, SUM(quantity) AS sold FROM order_items GROUP BY product_id) s ON s.product_id = p.id
SET p.stock = p.stock - s.sold
WHERE p.stock >= s.sold;

-- Upsert: insert, or update when the row already exists
INSERT INTO categories (id, name) VALUES (2, 'Tea and infusions')
ON DUPLICATE KEY UPDATE name = VALUES(name);

-- Delete with a condition
DELETE FROM orders WHERE status = 'returned';

SELECT * FROM categories ORDER BY id;

-- Undo everything. Use COMMIT instead to keep the changes.
ROLLBACK;
