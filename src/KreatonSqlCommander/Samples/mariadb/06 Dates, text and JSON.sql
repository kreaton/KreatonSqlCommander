-- Dates, text and JSON

-- Today, and other dates counted from it
SELECT CURDATE() AS today,
       CURDATE() - INTERVAL 7 DAY AS a_week_ago,
       DATE_FORMAT(CURDATE(), '%Y-%m-01') AS first_of_month,
       LAST_DAY(CURDATE()) AS last_of_month;

-- Days between two dates
SELECT id, order_date, DATEDIFF('2026-06-01', order_date) AS days
FROM orders
ORDER BY days;

-- Parts of a date
SELECT id, YEAR(order_date) AS year, MONTH(order_date) AS month, DAY(order_date) AS day
FROM orders;

-- Work with text
SELECT name,
       UPPER(name) AS upper_name,
       SUBSTR(name, 1, 1) AS initial,
       CHAR_LENGTH(name) AS characters,
       CONCAT(name, ' (', country, ')') AS label
FROM customers;

-- The part of an e-mail address after @
SELECT email, SUBSTRING_INDEX(email, '@', -1) AS domain
FROM customers
WHERE email IS NOT NULL;

-- Read values from JSON
SELECT name, JSON_VALUE(attributes, '$.roast') AS roast
FROM products
WHERE JSON_VALUE(attributes, '$.organic') = 1;

-- Build JSON from a table
SELECT JSON_ARRAYAGG(JSON_OBJECT('id', id, 'name', name)) AS json
FROM categories;
