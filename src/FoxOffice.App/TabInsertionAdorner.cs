using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace FoxOffice.App;

public sealed class TabInsertionAdorner : Adorner
{
    public double X { get; set; } public string Label { get; set; } = "";
    public TabInsertionAdorner(UIElement element) : base(element) { IsHitTestVisible = false; }
    protected override void OnRender(DrawingContext drawingContext)
    {
        var brush = new SolidColorBrush(Color.FromRgb(69, 139, 255)); drawingContext.DrawRectangle(brush, null, new Rect(X - 1, 0, 3, Math.Min(ActualHeight, 90))); var text = new FormattedText(Label, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 13, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip); double left = Math.Clamp(X + 7, 0, Math.Max(0, ActualWidth - text.Width - 12)); drawingContext.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(235, 245, 249, 255)), new Pen(brush, 1), new Rect(left - 4, 3, text.Width + 8, text.Height + 7), 4, 4); drawingContext.DrawText(text, new Point(left, 6));
    }
}
