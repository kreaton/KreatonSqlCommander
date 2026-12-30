# JSON

A path starts with `$`, the whole document: `$.name` is a property, `$.items[0]` is the first element.

```sql
SELECT name, attributes ->> '$.roast' AS roast, JSON_EXTRACT(attributes, '$.organic') AS organic
FROM products
WHERE attributes IS NOT NULL;
```

- `->>` gives the value as SQL text or number.
- `->` gives JSON, so text keeps its double quotes.

## Change a value

```sql
UPDATE products SET attributes = JSON_SET(attributes, '$.roast', 'medium-dark') WHERE id = 3;
```

## From an array to rows

```sql
SELECT j.value FROM JSON_EACH('["red", "green", "blue"]') j;
```

## From rows to JSON

```sql
SELECT JSON_GROUP_ARRAY(JSON_OBJECT('id', id, 'name', name)) FROM customers;
```
