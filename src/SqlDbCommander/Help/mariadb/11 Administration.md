# Administration

## Look around

```sql
SHOW DATABASES;
SHOW FULL TABLES;
SHOW CREATE TABLE orders;
SHOW INDEX FROM orders;
SHOW VARIABLES LIKE 'character_set%';
SHOW FULL PROCESSLIST;
```

`KILL 123` ends connection 123 from the process list. `KILL QUERY 123` stops only its running statement.

## Users and rights

Give an application only the rights it needs, and never the root account.

```text
CREATE USER 'app'@'localhost' IDENTIFIED BY 'a long password';
GRANT SELECT, INSERT, UPDATE, DELETE ON shop.* TO 'app'@'localhost';
SHOW GRANTS FOR 'app'@'localhost';
```

The part after `@` is the computer the user connects from. `'%'` means any computer.

## Maintenance

```sql
ANALYZE TABLE orders;
CHECK TABLE orders;
```

Back up with the command line tool:

```text
mariadb-dump --single-transaction --routines -u root -p shop > shop.sql
```

## Slow query

1. Press `Ctrl+L` to see the plan.
2. `type` = `ALL` reads the whole table. `ref`, `eq_ref` and `const` use an index. `rows` is an estimate of rows read.
3. Add an index on the columns in `WHERE` and `JOIN`, and look at the plan again.
