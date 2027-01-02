-- Creates a small web shop used by all other samples.
-- It makes its own database, kreaton_sample. Running it again starts over with fresh data.
CREATE DATABASE IF NOT EXISTS kreaton_sample DEFAULT CHARACTER SET utf8mb4;
USE kreaton_sample;

DROP VIEW IF EXISTS order_totals;
DROP TABLE IF EXISTS order_items;
DROP TABLE IF EXISTS orders;
DROP TABLE IF EXISTS products;
DROP TABLE IF EXISTS categories;
DROP TABLE IF EXISTS customers;
DROP TABLE IF EXISTS employees;

CREATE TABLE employees (
    id          INT AUTO_INCREMENT PRIMARY KEY,
    name        VARCHAR(80) NOT NULL,
    title       VARCHAR(80) NOT NULL,
    manager_id  INTEGER REFERENCES employees(id)
);

CREATE TABLE customers (
    id          INT AUTO_INCREMENT PRIMARY KEY,
    name        VARCHAR(80) NOT NULL,
    email       VARCHAR(120) UNIQUE,
    city        VARCHAR(60),
    country     CHAR(2) NOT NULL DEFAULT 'DK',
    created_at  DATE NOT NULL
);

CREATE TABLE categories (
    id    INT AUTO_INCREMENT PRIMARY KEY,
    name  VARCHAR(60) NOT NULL UNIQUE
);

CREATE TABLE products (
    id           INT AUTO_INCREMENT PRIMARY KEY,
    category_id  INTEGER REFERENCES categories(id),
    name         VARCHAR(100) NOT NULL,
    price        DECIMAL(10,2) NOT NULL CHECK (price >= 0),
    stock        INTEGER NOT NULL DEFAULT 0,
    attributes   JSON
);

CREATE TABLE orders (
    id           INT AUTO_INCREMENT PRIMARY KEY,
    customer_id  INTEGER NOT NULL REFERENCES customers(id),
    employee_id  INTEGER REFERENCES employees(id),
    order_date   DATE NOT NULL,
    status       VARCHAR(20) NOT NULL DEFAULT 'new'
);

CREATE TABLE order_items (
    order_id    INTEGER NOT NULL REFERENCES orders(id) ON DELETE CASCADE,
    product_id  INTEGER NOT NULL REFERENCES products(id),
    quantity    INTEGER NOT NULL CHECK (quantity > 0),
    unit_price  DECIMAL(10,2) NOT NULL,
    PRIMARY KEY (order_id, product_id)
);

CREATE INDEX ix_orders_customer ON orders (customer_id, order_date);
CREATE INDEX ix_products_category ON products (category_id);

INSERT INTO employees (id, name, title, manager_id) VALUES
    (1, 'Karen Holm',   'Managing director', NULL),
    (2, 'Jonas Lund',   'Head of sales',     1),
    (3, 'Mette Friis',  'Sales',             2),
    (4, 'Ali Demir',    'Sales',             2),
    (5, 'Signe Bach',   'Warehouse',         1);

INSERT INTO customers (id, name, email, city, country, created_at) VALUES
    (1, 'Anna Sørensen',  'anna@example.com',   'Aarhus',     'DK', '2025-01-14'),
    (2, 'Bo Nielsen',     'bo@example.com',     'København',  'DK', '2025-02-03'),
    (3, 'Clara Berg',     'clara@example.com',  'Oslo',       'NO', '2025-02-20'),
    (4, 'David Öberg',    'david@example.com',  'Malmö',      'SE', '2025-04-11'),
    (5, 'Eva Schmidt',    'eva@example.com',    'Hamburg',    'DE', '2025-06-30'),
    (6, 'Frederik Juhl',  NULL,                 'Aarhus',     'DK', '2025-09-08'),
    (7, 'Greta Lind',     'greta@example.com',  NULL,         'SE', '2025-11-19');

INSERT INTO categories (id, name) VALUES (1, 'Coffee'), (2, 'Tea'), (3, 'Equipment'), (4, 'Gift cards');

INSERT INTO products (id, category_id, name, price, stock, attributes) VALUES
    (1, 1, 'Ethiopia Yirgacheffe 250 g',  89.00, 120, '{"roast": "light", "organic": true}'),
    (2, 1, 'Colombia Huila 250 g',        79.00, 200, '{"roast": "medium", "organic": false}'),
    (3, 1, 'House espresso 1 kg',        249.00,  60, '{"roast": "dark", "organic": true}'),
    (4, 2, 'Earl Grey 100 g',             59.00,  80, '{"organic": true}'),
    (5, 2, 'Sencha 100 g',                69.00,   0, '{"organic": false}'),
    (6, 3, 'Hand grinder',               449.00,  15, '{"material": "steel"}'),
    (7, 3, 'Pour-over dripper',          149.00,  40, '{"material": "ceramic"}'),
    (8, NULL, 'Mystery box',             199.00,   5, NULL),
    (9, 2, 'Chai 100 g',                  65.00,  30, '{"organic": true}');

INSERT INTO orders (id, customer_id, employee_id, order_date, status) VALUES
    (1,  1, 3,    '2026-01-12', 'shipped'),
    (2,  2, 4,    '2026-01-25', 'shipped'),
    (3,  1, 3,    '2026-02-08', 'shipped'),
    (4,  3, NULL, '2026-02-19', 'shipped'),
    (5,  4, 4,    '2026-03-02', 'returned'),
    (6,  2, 3,    '2026-03-15', 'shipped'),
    (7,  1, NULL, '2026-04-04', 'shipped'),
    (8,  5, 4,    '2026-04-21', 'paid'),
    (9,  3, 3,    '2026-05-06', 'paid'),
    (10, 6, NULL, '2026-05-17', 'new');

INSERT INTO order_items (order_id, product_id, quantity, unit_price) VALUES
    (1, 1, 2, 85.00), (1, 7, 1, 149.00),
    (2, 3, 1, 239.00),
    (3, 1, 3, 89.00), (3, 6, 1, 449.00),
    (4, 4, 2, 59.00), (4, 5, 1, 69.00),
    (5, 6, 1, 449.00),
    (6, 2, 4, 79.00),
    (7, 3, 2, 249.00), (7, 4, 1, 59.00),
    (8, 7, 2, 149.00), (8, 2, 1, 79.00),
    (9, 1, 1, 89.00),
    (10, 8, 1, 199.00);

CREATE VIEW order_totals AS
SELECT o.id AS order_id, o.customer_id, o.order_date, o.status,
       SUM(i.quantity * i.unit_price) AS total
FROM orders o
JOIN order_items i ON i.order_id = o.id
GROUP BY o.id, o.customer_id, o.order_date, o.status;
