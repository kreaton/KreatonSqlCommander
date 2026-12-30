-- Joins

-- INNER JOIN: only rows with a match on both sides
SELECT o.id AS order_id, o.order_date, c.name AS customer
FROM orders o
INNER JOIN customers c ON c.id = o.customer_id
ORDER BY o.order_date;

-- LEFT JOIN: every customer, also those without orders
SELECT c.name, o.id AS order_id, o.order_date
FROM customers c
LEFT JOIN orders o ON o.customer_id = c.id
ORDER BY c.name, o.order_date;

-- Rows without a match: customers who never ordered
SELECT c.id, c.name
FROM customers c
LEFT JOIN orders o ON o.customer_id = c.id
WHERE o.id IS NULL;

-- RIGHT JOIN: every category, also those without products
SELECT p.name AS product, k.name AS category
FROM products p
RIGHT JOIN categories k ON k.id = p.category_id
ORDER BY k.name;

-- FULL JOIN does not exist in MariaDB. Combine a LEFT and a RIGHT JOIN instead.
SELECT p.name AS product, k.name AS category
FROM products p
LEFT JOIN categories k ON k.id = p.category_id
UNION ALL
SELECT p.name, k.name
FROM products p
RIGHT JOIN categories k ON k.id = p.category_id
WHERE p.id IS NULL;

-- Several tables: each line of each order
SELECT o.id AS order_id, c.name AS customer, p.name AS product, i.quantity, i.quantity * i.unit_price AS amount
FROM orders o
JOIN customers c ON c.id = o.customer_id
JOIN order_items i ON i.order_id = o.id
JOIN products p ON p.id = i.product_id
ORDER BY o.id, p.name;

-- SELF JOIN: employees with their manager
SELECT e.name AS employee, e.title, m.name AS manager
FROM employees e
LEFT JOIN employees m ON m.id = e.manager_id
ORDER BY m.name, e.name;

-- CROSS JOIN: every combination
SELECT k.name AS category, c.country
FROM categories k
CROSS JOIN (SELECT DISTINCT country FROM customers) c
ORDER BY k.name, c.country;

-- A filter in ON keeps all customers. The same filter in WHERE would remove those without a match.
SELECT c.name, o.id AS open_order, o.status
FROM customers c
LEFT JOIN orders o ON o.customer_id = c.id AND o.status IN ('new', 'paid')
ORDER BY c.name;
