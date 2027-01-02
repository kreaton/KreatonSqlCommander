-- Subqueries and common table expressions (WITH)

-- Products above the average price
SELECT name, price
FROM products
WHERE price > (SELECT AVG(price) FROM products);

-- EXISTS: customers with at least one paid order
SELECT c.name
FROM customers c
WHERE EXISTS (SELECT 1 FROM orders o WHERE o.customer_id = c.id AND o.status = 'paid');

-- NOT EXISTS: products that were never sold
SELECT p.name
FROM products p
WHERE NOT EXISTS (SELECT 1 FROM order_items i WHERE i.product_id = p.id);

-- A CTE names a step, so a long query reads from top to bottom
WITH revenue AS (
    SELECT customer_id, SUM(total) AS total
    FROM order_totals
    GROUP BY customer_id
)
SELECT c.name, r.total
FROM revenue r
JOIN customers c ON c.id = r.customer_id
WHERE r.total > 300
ORDER BY r.total DESC;

-- Recursive CTE: the organisation as a tree
WITH RECURSIVE staff AS (
    SELECT id, name, 0 AS level, CAST(name AS CHAR(500)) AS path
    FROM employees
    WHERE manager_id IS NULL
    UNION ALL
    SELECT e.id, e.name, s.level + 1, s.path || ' > ' || e.name
    FROM employees e
    JOIN staff s ON e.manager_id = s.id
)
SELECT level, name, path
FROM staff
ORDER BY path;

-- Recursive CTE: a list of the months in a year
WITH RECURSIVE months AS (
    SELECT 1 AS month
    UNION ALL
    SELECT month + 1 FROM months WHERE month < 12
)
SELECT m.month, COUNT(o.id) AS orders
FROM months m
LEFT JOIN orders o ON CAST(STRFTIME('%m', o.order_date) AS INTEGER) = m.month
GROUP BY m.month
ORDER BY m.month;
