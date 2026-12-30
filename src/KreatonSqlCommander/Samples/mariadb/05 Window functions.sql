-- Window functions calculate across rows without grouping them together

-- Rank customers by revenue
SELECT customer_id, SUM(total) AS revenue,
       RANK() OVER (ORDER BY SUM(total) DESC) AS place
FROM order_totals
GROUP BY customer_id;

-- Running total
SELECT order_id, order_date, total,
       SUM(total) OVER (ORDER BY order_date, order_id) AS running_total
FROM order_totals
ORDER BY order_date, order_id;

-- Compare with the previous order from the same customer
SELECT customer_id, order_date, total,
       total - LAG(total) OVER (PARTITION BY customer_id ORDER BY order_date) AS change_from_last
FROM order_totals
ORDER BY customer_id, order_date;

-- The most expensive product in each category
WITH ranked AS (
    SELECT k.name AS category, p.name AS product, p.price,
           ROW_NUMBER() OVER (PARTITION BY p.category_id ORDER BY p.price DESC) AS n
    FROM products p
    JOIN categories k ON k.id = p.category_id
)
SELECT category, product, price
FROM ranked
WHERE n = 1;

-- Share of the total
SELECT status, COUNT(*) AS orders,
       ROUND(100.0 * COUNT(*) / SUM(COUNT(*)) OVER (), 1) AS percent
FROM orders
GROUP BY status
ORDER BY orders DESC;
