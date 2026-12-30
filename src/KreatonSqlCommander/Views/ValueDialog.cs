using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using KreatonSqlCommander.Controls;
using KreatonSqlCommander.Core.Data;
using Microsoft.Win32;

namespace KreatonSqlCommander.Views;

/// <summary>Shows one value in full, and lets it be changed when the grid can be edited.</summary>
public static class ValueDialog
{
    public static string? Show(ResultColumn column, object? value, bool edit)
    {
        string? result = null;
        var w = new DialogWindow { Title = column.TypeName.Length > 0 ? $"{column.Name}  ({column.TypeName})" : column.Name, Width = 640, Height = 440, MinWidth = 360, MinHeight = 240 };
        var text = value is byte[] b ? Hex(b) : SqlText.Format(value, column.TypeName) ?? "";
        var box = new TextBox { Text = text, IsReadOnly = !edit, AcceptsReturn = true, AcceptsTab = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalContentAlignment = VerticalAlignment.Top, Padding = new Thickness(6), Tag = value is null ? "NULL" : null };
        box.SetResourceReference(Control.FontFamilyProperty, "CodeFont");
        var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        void Add(string label, Action run, bool primary = false)
        {
            var btn = new Button { Content = label, MinWidth = 84, Margin = new Thickness(8, 0, 0, 0) };
            if (primary) btn.SetResourceReference(FrameworkElement.StyleProperty, "Primary");
            btn.Click += (_, _) => run();
            bar.Children.Add(btn);
        }
        if (text.TrimStart() is ['{' or '[', ..]) Add("Format JSON", () =>
        {
            try { using var d = JsonDocument.Parse(box.Text); box.Text = JsonSerializer.Serialize(d, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }); }
            catch (JsonException e) { Msg.Info(e.Message, "Not valid JSON"); }
        });
        if (value is byte[] bytes) Add("Save bytes to file…", () =>
        {
            var d = new SaveFileDialog { FileName = column.Name + ".bin" };
            if (d.ShowDialog(w) == true) try { File.WriteAllBytes(d.FileName, bytes); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Msg.Error(e, "Could not save"); }
        });
        Add("Copy", () => ClipboardText.Set(box.Text));
        if (edit) { Add("Cancel", w.Close); Add("Use this value", () => { result = box.Text == text ? null : box.Text; w.Close(); }, true); }
        else Add("Close", w.Close, true);
        DockPanel.SetDock(bar, Dock.Bottom);
        var root = new DockPanel();
        root.Children.Add(bar);
        root.Children.Add(box);
        w.Content = root;
        w.Loaded += (_, _) => box.Focus();
        w.ShowDialog();
        return result;
    }

    static string Hex(byte[] b)
    {
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < Math.Min(b.Length, 8192); i += 16)
        {
            var part = b.AsSpan(i, Math.Min(16, b.Length - i));
            sb.Append($"{i:X6}  {string.Join(' ', part.ToArray().Select(x => x.ToString("X2"))),-47}  ");
            foreach (var x in part) sb.Append(x is >= 32 and < 127 ? (char)x : '.');
            sb.Append('\n');
        }
        if (b.Length > 8192) sb.Append($"… {b.Length:N0} bytes in all");
        return sb.ToString();
    }
}
