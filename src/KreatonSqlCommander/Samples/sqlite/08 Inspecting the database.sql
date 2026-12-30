-- Inspecting the database

-- Tables and views
SELECT type, name FROM sqlite_master WHERE type IN ('table', 'view') ORDER BY type, name;

-- Columns of a table
SELECT * FROM pragma_table_info('orders');

-- Foreign keys of a table
SELECT * FROM pragma_foreign_key_list('order_items');

-- How a query is run: SEARCH uses an index, SCAN reads everything
EXPLAIN QUERY PLAN
SELECT * FROM orders WHERE customer_id = 1;

-- Check the file for damage and for broken foreign keys
PRAGMA integrity_check;
PRAGMA foreign_key_check;

-- Engine version
SELECT SQLITE_VERSION();
