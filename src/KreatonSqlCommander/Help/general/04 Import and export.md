# Import and export

## Import CSV as a new table

Choose **Tools > Import CSV**. The delimiter, character set, header and decimal sign are detected. You can change them all.

The whole file is read before a type is suggested, and a type is only chosen when every value fits.

- Numbers with leading zeros, such as `00123`, stay text.
- Dates are recognised in ISO, Danish, German, British and American order. If both day and month could come first, the column is marked and day first is used. Choose another format in the list.
- `true/false`, `yes/no` and `ja/nej` become booleans.
- Empty fields become `NULL`.

If a row cannot be read, the import stops, the line number is shown and the new table is removed.

## Export

Select cells in a result and choose **Export**, or press `Ctrl+E`. You can export the selection or all rows, to CSV, TSV, Excel, JSON, SQL `INSERT`, Markdown, HTML or XML, as a file or to the clipboard.

For Excel with Danish settings, use the Excel format, or CSV with semicolon and decimal comma.

If a result was cut at the row limit, only the rows that were read are exported. Raise the limit under **File > Settings** to get the rest.
