# JSON

A path starts with `$`, the whole document: `$.name` is a property, `$.items[0]` is the first element.

```sql
SELECT name, JSON_VALUE(attributes, '$.roast') AS roast, JSON_VALUE(attributes, '$.organic') AS organic
FROM products
WHERE attributes IS NOT NULL;
```

- `JSON_VALUE` gives a single value as text.
- `JSON_QUERY` gives an object or an array.
- `JSON_EXTRACT` gives JSON, so text keeps its double quotes. Use `JSON_UNQUOTE` to remove them.
- The operators `->` and `->>` from MySQL do not work in MariaDB.

## Change a value

```sql
UPDATE products SET attributes = JSON_SET(attributes, '$.roast', 'medium-dark') WHERE id = 3;
```

## From an array to rows

```sql
SELECT j.colour
FROM JSON_TABLE('["red", "green", "blue"]', '$[*]' COLUMNS (colour VARCHAR(20) PATH '$')) j;
```

## From rows to JSON

```sql
SELECT JSON_ARRAYAGG(JSON_OBJECT('id', id, 'name', name)) FROM customers;
```
