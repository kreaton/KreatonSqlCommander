using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace KreatonSqlCommander.Controls;

/// <summary>Line icons on a 16 x 16 grid. They take the text colour around them, so they follow the theme.</summary>
public sealed class Icon : FrameworkElement
{
    // Text starting with "F" is filled, everything else is drawn as a line.
    static readonly Dictionary<string, string> Paths = new()
    {
        ["play"] = "FM4.5,2.5 L13,8 L4.5,13.5 Z",
        ["playline"] = "M2.5,3 L7.5,8 L2.5,13 Z M10,4.5 H14 M10,8 H14 M10,11.5 H14",
        ["stop"] = "FM4,4 H12 V12 H4 Z",
        ["plan"] = "M2.5,2.5 H7 V6 H2.5 Z M9,10 H13.5 V13.5 H9 Z M4.75,6 V11.75 H9",
        ["database"] = "M3,4 A5,2 0 1 1 13,4 A5,2 0 1 1 3,4 M3,4 V12 A5,2 0 0 0 13,12 V4 M3,8 A5,2 0 0 0 13,8",
        ["table"] = "M2,3 H14 V13 H2 Z M2,6.3 H14 M6.5,6.3 V13 M2,9.6 H14",
        ["view"] = "M1.5,8 C4,3.5 12,3.5 14.5,8 C12,12.5 4,12.5 1.5,8 Z M6,8 A2,2 0 1 1 10,8 A2,2 0 1 1 6,8",
        ["column"] = "M5,2.5 H11 V13.5 H5 Z M5,6 H11 M5,9.8 H11",
        ["key"] = "M2.5,10.5 A3,3 0 1 1 8.5,10.5 A3,3 0 1 1 2.5,10.5 M7.6,8.4 L13.5,2.5 M11,5 L13,7",
        ["index"] = "M2.5,4 H8 M2.5,8 H6.5 M2.5,12 H8 M12,3 V13 M9.8,10.8 L12,13 L14.2,10.8",
        ["link"] = "M6.5,9.5 L9.5,6.5 M7.5,4.5 L9,3 A2.8,2.8 0 0 1 13,7 L11.5,8.5 M8.5,11.5 L7,13 A2.8,2.8 0 0 1 3,9 L4.5,7.5",
        ["trigger"] = "M9,1.5 L3.5,9 H8 L7,14.5 L12.5,7 H8 Z",
        ["routine"] = "M6,2.5 C4,2.5 4.5,7.5 2.5,8 C4.5,8.5 4,13.5 6,13.5 M10,2.5 C12,2.5 11.5,7.5 13.5,8 C11.5,8.5 12,13.5 10,13.5",
        ["folder"] = "M1.5,3.5 H6 L7.5,5.5 H14.5 V13 H1.5 Z",
        ["file"] = "M3.5,1.5 H9.5 L12.5,4.5 V14.5 H3.5 Z M9.5,1.5 V4.5 H12.5",
        ["save"] = "M2.5,2.5 H11 L13.5,5 V13.5 H2.5 Z M5,2.5 V6 H10 V2.5 M5,13.5 V9.5 H11 V13.5",
        ["plus"] = "M8,3 V13 M3,8 H13",
        ["minus"] = "M3,8 H13",
        ["close"] = "M4,4 L12,12 M12,4 L4,12",
        ["maximize"] = "M3.5,3.5 H12.5 V12.5 H3.5 Z",
        ["restore"] = "M3.5,5.5 H10.5 V12.5 H3.5 Z M5.5,5.5 V3.5 H12.5 V10.5 H10.5",
        ["refresh"] = "M13,8 A5,5 0 1 1 11.5,4.4 M13,2 V5 H10",
        ["undo"] = "M3,6 H10 A3.5,3.5 0 0 1 10,13 H6 M6,3 L3,6 L6,9",
        ["search"] = "M2.5,7 A4.5,4.5 0 1 1 11.5,7 A4.5,4.5 0 1 1 2.5,7 M10.3,10.3 L14,14",
        ["settings"] = "M2,4.5 H8 M12,4.5 H14 M8,4.5 A2,2 0 1 1 12,4.5 A2,2 0 1 1 8,4.5 M2,11.5 H4 M8,11.5 H14 M4,11.5 A2,2 0 1 1 8,11.5 A2,2 0 1 1 4,11.5",
        ["help"] = "M1.5,8 A6.5,6.5 0 1 1 14.5,8 A6.5,6.5 0 1 1 1.5,8 M6,6.3 A2,2 0 1 1 8,8.4 V9.4 M8,11.3 V11.8",
        ["ai"] = "M8,1.5 C8.4,5.5 10.5,7.6 14.5,8 C10.5,8.4 8.4,10.5 8,14.5 C7.6,10.5 5.5,8.4 1.5,8 C5.5,7.6 7.6,5.5 8,1.5 Z",
        ["history"] = "M2.6,5.8 A5.8,5.8 0 1 1 2.2,8.6 M2.2,2.8 V6 H5.4 M8,4.8 V8.3 L10.5,9.8",
        ["export"] = "M8,10 V2 M5,4.8 L8,1.8 L11,4.8 M2.5,9 V13.5 H13.5 V9",
        ["import"] = "M8,2 V10 M5,7.2 L8,10.2 L11,7.2 M2.5,9 V13.5 H13.5 V9",
        ["copy"] = "M5.5,5.5 H13.5 V13.5 H5.5 Z M3.5,10.5 H2.5 V2.5 H10.5 V3.5",
        ["builder"] = "M1.5,2.5 H6.5 V7 H1.5 Z M9.5,9 H14.5 V13.5 H9.5 Z M6.5,4.75 H12 V9",
        ["check"] = "M3,8.5 L6.5,12 L13,4.5",
        ["trash"] = "M2.5,4.5 H13.5 M6,4.5 V2.5 H10 V4.5 M4,4.5 L4.7,13.5 H11.3 L12,4.5",
        ["edit"] = "M3,13 L3.6,10 L10.8,2.8 L13.2,5.2 L6,12.4 Z",
        ["left"] = "M10,3 L5,8 L10,13",
        ["right"] = "M6,3 L11,8 L6,13",
        ["up"] = "M3,10 L8,5 L13,10",
        ["down"] = "M3,6 L8,11 L13,6",
        ["warning"] = "M8,2 L14.5,13.5 H1.5 Z M8,6.5 V9.7 M8,11.4 V11.9",
        ["message"] = "M2,3 H14 V11 H8 L5,14 V11 H2 Z",
        ["send"] = "M2,8 L14,2.5 L10,13.5 L7.5,9 Z",
        ["dot"] = "FM5,8 A3,3 0 1 1 11,8 A3,3 0 1 1 5,8",
        ["insert"] = "M2,3 V13 M14,8 H5.5 M8.5,5 L5.5,8 L8.5,11",
    };
    static readonly Dictionary<string, Geometry> Cache = [];

    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(nameof(Kind), typeof(string), typeof(Icon),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(typeof(Icon),
        new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.Inherits));

    public string Kind { get => (string)GetValue(KindProperty); set => SetValue(KindProperty, value); }
    public Brush Foreground { get => (Brush)GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }

    static Icon()
    {
        // Defaults through metadata, so that templates can still override them
        var t = typeof(Icon);
        WidthProperty.OverrideMetadata(t, new FrameworkPropertyMetadata(16.0));
        HeightProperty.OverrideMetadata(t, new FrameworkPropertyMetadata(16.0));
        VerticalAlignmentProperty.OverrideMetadata(t, new FrameworkPropertyMetadata(VerticalAlignment.Center));
        HorizontalAlignmentProperty.OverrideMetadata(t, new FrameworkPropertyMetadata(HorizontalAlignment.Center));
    }
    public Icon() { }
    public Icon(string kind, string? brush = null) : this()
    {
        Kind = kind;
        if (brush != null) SetResourceReference(ForegroundProperty, brush);
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (!Paths.TryGetValue(Kind ?? "", out var data)) return;
        bool fill = data[0] == 'F';
        if (!Cache.TryGetValue(Kind!, out var g)) { g = Geometry.Parse(fill ? data[1..] : data); g.Freeze(); Cache[Kind!] = g; }
        double scale = Math.Min(ActualWidth, ActualHeight) / 16;
        dc.PushTransform(new ScaleTransform(scale, scale));
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, 16, 16));
        dc.DrawGeometry(fill ? Foreground : null, fill ? null : new Pen(Foreground, 1.25) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, g);
        dc.Pop();
    }
}
