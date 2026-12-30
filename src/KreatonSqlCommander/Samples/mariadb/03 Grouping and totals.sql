-- Grouping and totals

-- Totals for the whole table
SELECT COUNT(*) AS customers, COUNT(email) AS with_email, MIN(created_at) AS first_created
FROM customers;

-- Customers in each country
SELECT country, COUNT(*) AS customers
FROM customers
GROUP BY country
ORDER BY customers DESC;

-- Revenue for each customer
SELECT c.name, COUNT(DISTINCT o.id) AS orders, SUM(i.quantity * i.unit_price) AS revenue
FROM customers c
JOIN orders o ON o.customer_id = c.id
JOIN order_items i ON i.order_id = o.id
GROUP BY c.id, c.name
ORDER BY revenue DESC;

-- HAVING filters groups, WHERE filters rows
SELECT p.name, SUM(i.quantity) AS sold
FROM order_items i
JOIN products p ON p.id = i.product_id
GROUP BY p.id, p.name
HAVING SUM(i.quantity) >= 3
ORDER BY sold DESC;

-- Revenue by month
SELECT DATE_FORMAT(order_date, '%Y-%m') AS month, SUM(total) AS revenue
FROM order_totals
GROUP BY DATE_FORMAT(order_date, '%Y-%m')
ORDER BY month;

-- Join the values of a group into one text
SELECT o.id, GROUP_CONCAT(p.name ORDER BY p.name SEPARATOR ', ') AS products
FROM orders o
JOIN order_items i ON i.order_id = o.id
JOIN products p ON p.id = i.product_id
GROUP BY o.id;

-- Pivot: one column for each status
SELECT c.name,
       SUM(CASE WHEN o.status = 'shipped' THEN 1 ELSE 0 END) AS shipped,
       SUM(CASE WHEN o.status = 'paid' THEN 1 ELSE 0 END) AS paid,
       SUM(CASE WHEN o.status = 'new' THEN 1 ELSE 0 END) AS new_orders
FROM customers c
JOIN orders o ON o.customer_id = c.id
GROUP BY c.id, c.name
ORDER BY c.name;
