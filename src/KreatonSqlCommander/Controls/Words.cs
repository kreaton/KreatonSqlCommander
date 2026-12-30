namespace KreatonSqlCommander.Controls;

public static class Words
{
    public static string Rows(long n) => n == 1 ? "1 row" : $"{n:N0} rows";
    public static string Cells(long n) => n == 1 ? "1 cell" : $"{n:N0} cells";
}
