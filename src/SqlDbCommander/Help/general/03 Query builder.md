# Query builder

Open it with `Ctrl+Shift+Q`.

- Double-click a table in the list to add it. Tables with a foreign key between them are joined automatically.
- Tick a column to include it.
- Drag a column onto a column in another table to join them.
- Click a join line to change its type or remove it.

## The grid below

| Column | Use |
|---|---|
| Show | Include the column in the output. Clear it to only filter or sort |
| Total | `SUM`, `COUNT` and so on. The other columns are then grouped |
| Sort | Sort order. The rows are sorted from the top of the grid downwards |
| Filter | A value (`Oslo`), or an operator with a value: `> 100`, `LIKE A%`, `IN (1, 2)`, `IS NULL` |
| Or | A second filter. A row is included when all the filters in one of the two columns match |

The SQL is updated as you work. **Open in editor** moves it to a query tab.
