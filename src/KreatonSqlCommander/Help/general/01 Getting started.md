# Getting started

1. Choose **File > New connection**, or **File > Create sample database** to try everything with a small web shop.
2. Open a query tab with `Ctrl+N`.
3. Write SQL and press `F5`.

Right-click a table in the explorer to edit its data, see its structure, script it or import into the same database.

Everything under **Samples** opens in a new query tab.

## The result

- Every statement with rows gets its own grid. Messages, row counts and errors are on the tab **Messages**.
- Results stop at 10,000 rows. Change the limit under **File > Settings**.
- `Ctrl+C` copies the selected cells. Right-click for more formats.

## Data editing

Open a table with **Edit data**. Changed cells are marked and nothing is saved until you choose **Save**. **Preview SQL** shows the statements first. Everything is saved in one transaction: if one row fails, nothing is changed.

A table needs a primary key or a unique key before rows can be edited. In SQLite the hidden `rowid` is used when there is no key.
