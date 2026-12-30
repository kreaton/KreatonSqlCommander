-- Dates, text and JSON

-- Today, and other dates counted from it
SELECT DATE('now') AS today,
       DATE('now', '-7 days') AS a_week_ago,
       DATE('now', 'start of month') AS first_of_month,
       DATE('now', 'start of month', '+1 month', '-1 day') AS last_of_month;

-- Days between two dates
SELECT id, order_date, CAST(JULIANDAY('2026-06-01') - JULIANDAY(order_date) AS INTEGER) AS days
FROM orders
ORDER BY days;

-- Parts of a date
SELECT id, STRFTIME('%Y', order_date) AS year, STRFTIME('%m', order_date) AS month, STRFTIME('%d', order_date) AS day
FROM orders;

-- Work with text
SELECT name,
       UPPER(name) AS upper_name,
       SUBSTR(name, 1, 1) AS initial,
       LENGTH(name) AS characters,
       name || ' (' || country || ')' AS label
FROM customers;

-- The part of an e-mail address after @
SELECT email, SUBSTR(email, INSTR(email, '@') + 1) AS domain
FROM customers
WHERE email IS NOT NULL;

-- Read values from JSON
SELECT name, attributes ->> '$.roast' AS roast
FROM products
WHERE attributes ->> '$.organic' = 1;

-- Build JSON from a table
SELECT JSON_GROUP_ARRAY(JSON_OBJECT('id', id, 'name', name)) AS json
FROM categories;
