using System.Globalization;
using System.Windows;
using System.Windows.Media;
using TreeScope.Models;
using WpfBrush = System.Windows.Media.Brush;
using WpfBrushes = System.Windows.Media.Brushes;
using WpfColor = System.Windows.Media.Color;
using WpfFontFamily = System.Windows.Media.FontFamily;
using WpfPen = System.Windows.Media.Pen;
using WpfPoint = System.Windows.Point;
using WpfSolidColorBrush = System.Windows.Media.SolidColorBrush;
using WpfTypeface = System.Windows.Media.Typeface;

namespace TreeScope.Controls;

public sealed class TreemapControl : FrameworkElement
{
    public static readonly DependencyProperty RootProperty = DependencyProperty.Register(
        nameof(Root),
        typeof(DiskItem),
        typeof(TreemapControl),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly WpfColor[] Palette =
    [
        WpfColor.FromRgb(30, 144, 135),
        WpfColor.FromRgb(67, 119, 197),
        WpfColor.FromRgb(222, 144, 46),
        WpfColor.FromRgb(157, 93, 168),
        WpfColor.FromRgb(76, 151, 91),
        WpfColor.FromRgb(198, 92, 86),
        WpfColor.FromRgb(92, 110, 128),
        WpfColor.FromRgb(208, 180, 72)
    ];

    public DiskItem? Root
    {
        get => (DiskItem?)GetValue(RootProperty);
        set => SetValue(RootProperty, value);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);

        var bounds = new Rect(0, 0, ActualWidth, ActualHeight);
        drawingContext.DrawRectangle(new WpfSolidColorBrush(WpfColor.FromRgb(248, 250, 252)), null, bounds);

        if (Root is null || Root.SizeBytes <= 0 || Root.Children.Count == 0)
        {
            DrawCenteredText(drawingContext, "Scan a folder to see the space map", bounds, 15, WpfBrushes.SlateGray);
            return;
        }

        var inner = new Rect(10, 10, Math.Max(0, bounds.Width - 20), Math.Max(0, bounds.Height - 20));
        DrawTiles(drawingContext, Root.Children.Where(child => child.SizeBytes > 0).Take(36).ToList(), inner, 0);
    }

    private static void DrawTiles(DrawingContext drawingContext, IReadOnlyList<DiskItem> items, Rect bounds, int depth)
    {
        if (items.Count == 0 || bounds.Width < 4 || bounds.Height < 4)
        {
            return;
        }

        var total = items.Sum(item => item.SizeBytes);
        if (total <= 0)
        {
            return;
        }

        var horizontal = bounds.Width >= bounds.Height;
        var offset = horizontal ? bounds.X : bounds.Y;

        for (var index = 0; index < items.Count; index++)
        {
            var item = items[index];
            var share = item.SizeBytes / (double)total;
            var length = (horizontal ? bounds.Width : bounds.Height) * share;
            var tile = horizontal
                ? new Rect(offset, bounds.Y, length, bounds.Height)
                : new Rect(bounds.X, offset, bounds.Width, length);

            offset += length;

            var color = Palette[(index + depth * 3) % Palette.Length];
            var fill = new WpfSolidColorBrush(WpfColor.FromRgb(
                Blend(color.R, 255, depth * 0.05),
                Blend(color.G, 255, depth * 0.05),
                Blend(color.B, 255, depth * 0.05)));

            drawingContext.DrawRectangle(fill, new WpfPen(WpfBrushes.White, 1), Deflate(tile, 1));

            if (tile.Width > 92 && tile.Height > 42)
            {
                DrawLabel(drawingContext, item, Deflate(tile, 8));
            }

            if (item.Children.Count > 0 && tile.Width > 170 && tile.Height > 105 && depth < 3)
            {
                DrawTiles(
                    drawingContext,
                    item.Children.Where(child => child.SizeBytes > 0).Take(12).ToList(),
                    Deflate(tile, 18),
                    depth + 1);
            }
        }
    }

    private static byte Blend(byte channel, byte target, double amount)
    {
        amount = Math.Clamp(amount, 0, 0.35);
        return (byte)Math.Round(channel + (target - channel) * amount);
    }

    private static Rect Deflate(Rect rect, double amount)
    {
        var width = Math.Max(0, rect.Width - amount * 2);
        var height = Math.Max(0, rect.Height - amount * 2);
        return new Rect(rect.X + amount, rect.Y + amount, width, height);
    }

    private static void DrawLabel(DrawingContext drawingContext, DiskItem item, Rect bounds)
    {
        drawingContext.PushClip(new RectangleGeometry(bounds));

        var titleText = CreateText(TrimForTile(item.Name, bounds.Width, 13), 13, FontWeights.SemiBold, WpfBrushes.White);
        var sizeText = CreateText(item.SizeText, 11, FontWeights.Normal, WpfBrushes.White);

        drawingContext.DrawText(titleText, new WpfPoint(bounds.X, bounds.Y));
        drawingContext.DrawText(sizeText, new WpfPoint(bounds.X, bounds.Y + Math.Min(20, bounds.Height / 2)));
        drawingContext.Pop();
    }

    private static void DrawCenteredText(DrawingContext drawingContext, string text, Rect bounds, double size, WpfBrush brush)
    {
        var formatted = CreateText(text, size, FontWeights.Normal, brush);
        var point = new WpfPoint(
            bounds.X + Math.Max(0, (bounds.Width - formatted.Width) / 2),
            bounds.Y + Math.Max(0, (bounds.Height - formatted.Height) / 2));
        drawingContext.DrawText(formatted, point);
    }

    private static string TrimForTile(string text, double width, double fontSize)
    {
        var maxCharacters = Math.Max(6, (int)(width / (fontSize * 0.58)));
        return text.Length <= maxCharacters ? text : text[..Math.Max(1, maxCharacters - 1)] + "...";
    }

    private static FormattedText CreateText(string text, double size, FontWeight weight, WpfBrush brush)
    {
        return new FormattedText(
            text,
            CultureInfo.CurrentCulture,
            System.Windows.FlowDirection.LeftToRight,
            new WpfTypeface(new WpfFontFamily("Segoe UI"), FontStyles.Normal, weight, FontStretches.Normal),
            size,
            brush,
            1.0);
    }
}
