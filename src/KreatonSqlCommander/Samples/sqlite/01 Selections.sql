-- Selections. Place the caret in one statement and press Ctrl+Enter to run only that one.

-- All columns
SELECT * FROM customers LIMIT 100;

-- Chosen columns with new headings
SELECT name AS customer, city, country
FROM customers
ORDER BY name;

-- Several conditions
SELECT name, price, stock
FROM products
WHERE price BETWEEN 50 AND 200
  AND stock > 0
ORDER BY price DESC;

-- A list of values
SELECT name, country
FROM customers
WHERE country IN ('DK', 'SE', 'NO');

-- Text search: % is any text, _ is one character
SELECT name, email
FROM customers
WHERE name LIKE '%berg%' OR email LIKE 'a%';

-- Missing values: = NULL never matches, use IS NULL
SELECT name, email
FROM customers
WHERE email IS NULL;

-- Replace missing values in the output
SELECT name, COALESCE(city, '(unknown)') AS city
FROM customers;

-- Unique values
SELECT DISTINCT country
FROM customers
ORDER BY country;

-- Conditional column
SELECT name, stock,
       CASE WHEN stock = 0 THEN 'sold out'
            WHEN stock < 20 THEN 'low'
            ELSE 'in stock'
       END AS availability
FROM products
ORDER BY stock;

-- Page 2 with three rows on each page
SELECT id, name
FROM customers
ORDER BY id
LIMIT 3 OFFSET 3;

-- Orders in one quarter
SELECT id, order_date, status
FROM orders
WHERE order_date >= '2026-01-01' AND order_date < '2026-04-01'
ORDER BY order_date;
