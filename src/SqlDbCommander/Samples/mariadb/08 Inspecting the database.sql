-- Inspecting the database

-- Tables and views
SHOW FULL TABLES;

-- Columns of a table
DESCRIBE orders;

-- Size of each table
SELECT table_name, table_rows, ROUND((data_length + index_length) / 1024) AS kb
FROM information_schema.TABLES
WHERE table_schema = DATABASE() AND table_type = 'BASE TABLE'
ORDER BY kb DESC;

-- Foreign keys
SELECT table_name, column_name, referenced_table_name, referenced_column_name
FROM information_schema.KEY_COLUMN_USAGE
WHERE table_schema = DATABASE() AND referenced_table_name IS NOT NULL;

-- How a query is run. In the column "type", ALL means that the whole table is read.
EXPLAIN SELECT * FROM orders WHERE customer_id = 1;

-- What the server is doing now
SHOW FULL PROCESSLIST;

-- Server version
SELECT VERSION();
