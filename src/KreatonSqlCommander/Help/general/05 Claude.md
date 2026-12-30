# Claude

Claude can write, explain, repair and improve SQL. It knows your table and column names, so its queries fit your database.

## Set up

1. Create an API key at `platform.claude.com`. Use of the API is billed separately from a Claude subscription.
2. Choose **File > Settings**, paste the key and select a model.

The key is encrypted for your Windows user and stored on this computer.

## What is sent

- Your question, and the SQL you ask about.
- Names and types of tables, columns and foreign keys in the current database.
- The error message, when you ask for a repair.

Rows from your tables are not sent. Values that you have written in the SQL itself are part of it.

## Use

- **Ask** in the panel on the right (`Alt+3`).
- **Explain**, **Fix** and **Optimize** work on the selection, or on the statement at the caret.
- `Ctrl+Alt+Space` continues the SQL at the caret. Write a comment first, such as `-- customers without orders since March`, and let Claude write the rest.

Read the SQL before you run it, above all when it changes data. Nothing from Claude is run automatically.
