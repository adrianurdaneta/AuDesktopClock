using System;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Media;

namespace DesktopClock;

// https://stackoverflow.com/a/49636033
[ContentProperty("Text")]
public class OutlinedTextBlock : FrameworkElement
{
    private void UpdatePen()
    {
        // Twice as thick, since the outline is clipped to outside the text and the inner half is hidden.
        _Pen = new Pen(Stroke, StrokeThickness * 2)
        {
            DashCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round,
            StartLineCap = PenLineCap.Round
        };

        InvalidateVisual();
    }

    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(
      "Fill",
      typeof(Brush),
      typeof(OutlinedTextBlock),
      new FrameworkPropertyMetadata(Brushes.Black, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(
      "Stroke",
      typeof(Brush),
      typeof(OutlinedTextBlock),
      new FrameworkPropertyMetadata(Brushes.Black, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty StrokeThicknessProperty = DependencyProperty.Register(
      "StrokeThickness",
      typeof(double),
      typeof(OutlinedTextBlock),
      new FrameworkPropertyMetadata(1d, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FontFamilyProperty = TextElement.FontFamilyProperty.AddOwner(
      typeof(OutlinedTextBlock),
      new FrameworkPropertyMetadata(OnFormattedTextInvalidated));

    public static readonly DependencyProperty FontSizeProperty = TextElement.FontSizeProperty.AddOwner(
      typeof(OutlinedTextBlock),
      new FrameworkPropertyMetadata(OnFormattedTextInvalidated));

    public static readonly DependencyProperty FontStretchProperty = TextElement.FontStretchProperty.AddOwner(
      typeof(OutlinedTextBlock),
      new FrameworkPropertyMetadata(OnFormattedTextInvalidated));

    public static readonly DependencyProperty FontStyleProperty = TextElement.FontStyleProperty.AddOwner(
      typeof(OutlinedTextBlock),
      new FrameworkPropertyMetadata(OnFormattedTextInvalidated));

    public static readonly DependencyProperty FontWeightProperty = TextElement.FontWeightProperty.AddOwner(
      typeof(OutlinedTextBlock),
      new FrameworkPropertyMetadata(OnFormattedTextInvalidated));

    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
      "Text",
      typeof(string),
      typeof(OutlinedTextBlock),
      new FrameworkPropertyMetadata(OnFormattedTextInvalidated));

    public static readonly DependencyProperty TextAlignmentProperty = DependencyProperty.Register(
      "TextAlignment",
      typeof(TextAlignment),
      typeof(OutlinedTextBlock),
      new FrameworkPropertyMetadata(OnFormattedTextUpdated));

    public static readonly DependencyProperty TextDecorationsProperty = DependencyProperty.Register(
      "TextDecorations",
      typeof(TextDecorationCollection),
      typeof(OutlinedTextBlock),
      new FrameworkPropertyMetadata(OnFormattedTextUpdated));

    public static readonly DependencyProperty TextTrimmingProperty = DependencyProperty.Register(
      "TextTrimming",
      typeof(TextTrimming),
      typeof(OutlinedTextBlock),
      new FrameworkPropertyMetadata(OnFormattedTextUpdated));

    public static readonly DependencyProperty TextWrappingProperty = DependencyProperty.Register(
      "TextWrapping",
      typeof(TextWrapping),
      typeof(OutlinedTextBlock),
      new FrameworkPropertyMetadata(TextWrapping.NoWrap, OnFormattedTextUpdated));

    public static readonly DependencyProperty TabularDigitsProperty = DependencyProperty.Register(
      "TabularDigits",
      typeof(bool),
      typeof(OutlinedTextBlock),
      new FrameworkPropertyMetadata(false, OnFormattedTextInvalidated));

    private FormattedText _FormattedText;
    private Geometry _TextGeometry;
    private Pen _Pen;
    private Geometry _clipGeometry;
    private Size _lastArrangeSize;

    public Brush Fill
    {
        get => (Brush)GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    public FontFamily FontFamily
    {
        get => (FontFamily)GetValue(FontFamilyProperty);
        set => SetValue(FontFamilyProperty, value);
    }

    [TypeConverter(typeof(FontSizeConverter))]
    public double FontSize
    {
        get => (double)GetValue(FontSizeProperty);
        set => SetValue(FontSizeProperty, value);
    }

    public FontStretch FontStretch
    {
        get => (FontStretch)GetValue(FontStretchProperty);
        set => SetValue(FontStretchProperty, value);
    }

    public FontStyle FontStyle
    {
        get => (FontStyle)GetValue(FontStyleProperty);
        set => SetValue(FontStyleProperty, value);
    }

    public FontWeight FontWeight
    {
        get => (FontWeight)GetValue(FontWeightProperty);
        set => SetValue(FontWeightProperty, value);
    }

    public Brush Stroke
    {
        get => (Brush)GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    public double StrokeThickness
    {
        get => (double)GetValue(StrokeThicknessProperty);
        set => SetValue(StrokeThicknessProperty, value);
    }

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public TextAlignment TextAlignment
    {
        get => (TextAlignment)GetValue(TextAlignmentProperty);
        set => SetValue(TextAlignmentProperty, value);
    }

    public TextDecorationCollection TextDecorations
    {
        get => (TextDecorationCollection)GetValue(TextDecorationsProperty);
        set => SetValue(TextDecorationsProperty, value);
    }

    public TextTrimming TextTrimming
    {
        get => (TextTrimming)GetValue(TextTrimmingProperty);
        set => SetValue(TextTrimmingProperty, value);
    }

    public TextWrapping TextWrapping
    {
        get => (TextWrapping)GetValue(TextWrappingProperty);
        set => SetValue(TextWrappingProperty, value);
    }

    public bool TabularDigits
    {
        get => (bool)GetValue(TabularDigitsProperty);
        set => SetValue(TabularDigitsProperty, value);
    }

    public OutlinedTextBlock()
    {
        UpdatePen();
        TextDecorations = [];
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        EnsureGeometry();

        drawingContext.DrawGeometry(Fill, null, _TextGeometry);

        // With a solid background the outline is transparent, so skip it; its clip geometry is the most expensive part of redrawing the clock each second.
        if (!HasVisibleStroke())
        {
            return;
        }

        _clipGeometry ??= BuildOutsideClipGeometry();
        drawingContext.PushClip(_clipGeometry);
        drawingContext.DrawGeometry(null, _Pen, _TextGeometry);
        drawingContext.Pop();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (ShouldUseTabularLayout())
            return MeasureTabular();

        EnsureFormattedText();

        // constrain the formatted text according to the available size

        var w = availableSize.Width;
        var h = availableSize.Height;

        // the Math.Min call is important - without this constraint (which seems arbitrary, but is the maximum allowable text width), things blow up when availableSize is infinite in both directions
        // the Math.Max call is to ensure we don't hit zero, which will cause MaxTextHeight to throw
        _FormattedText.MaxTextWidth = Math.Min(3579139, w);
        _FormattedText.MaxTextHeight = Math.Max(0.0001d, h);

        // return the desired size
        return new Size(Math.Ceiling(_FormattedText.Width), Math.Ceiling(_FormattedText.Height));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        _lastArrangeSize = finalSize;

        if (!ShouldUseTabularLayout())
        {
            EnsureFormattedText();

            // update the formatted text with the final size
            _FormattedText.MaxTextWidth = finalSize.Width;
            _FormattedText.MaxTextHeight = Math.Max(0.0001d, finalSize.Height);
        }

        // need to re-generate the geometry now that the dimensions have changed
        _TextGeometry = null;
        UpdatePen();

        return finalSize;
    }

    private static void OnFormattedTextInvalidated(DependencyObject dependencyObject,
      DependencyPropertyChangedEventArgs e)
    {
        var outlinedTextBlock = (OutlinedTextBlock)dependencyObject;
        outlinedTextBlock._FormattedText = null;
        outlinedTextBlock._TextGeometry = null;

        outlinedTextBlock.InvalidateMeasure();
        outlinedTextBlock.InvalidateVisual();
    }

    private static void OnFormattedTextUpdated(DependencyObject dependencyObject, DependencyPropertyChangedEventArgs e)
    {
        var outlinedTextBlock = (OutlinedTextBlock)dependencyObject;
        outlinedTextBlock.UpdateFormattedText();
        outlinedTextBlock._TextGeometry = null;

        outlinedTextBlock.InvalidateMeasure();
        outlinedTextBlock.InvalidateVisual();
    }

    private void EnsureFormattedText()
    {
        if (_FormattedText != null)
        {
            return;
        }

        _FormattedText = CreateFormattedText(Text ?? "");
        UpdateFormattedText();
    }

    /// <summary>
    /// Resolves sub-family font names such as "Arial Narrow" with a non-regular weight by falling back
    /// to the canonical family name ("Arial") and the glyph's stretch (Condensed) when WPF otherwise drops the weight.
    /// </summary>
    public static Typeface ResolveTypeface(FontFamily fontFamily, FontStyle fontStyle, FontWeight fontWeight, FontStretch fontStretch)
    {
        var typeface = new Typeface(fontFamily, fontStyle, fontWeight, fontStretch);

        if (typeface.TryGetGlyphTypeface(out var glyph) &&
            glyph.Weight != fontWeight &&
            glyph.FamilyNames.TryGetValue(CultureInfo.GetCultureInfo(1033), out var canonicalFamily) &&
            !string.Equals(canonicalFamily, fontFamily.Source, StringComparison.OrdinalIgnoreCase))
        {
            var candidate = new Typeface(new FontFamily(canonicalFamily), fontStyle, fontWeight, glyph.Stretch);
            if (candidate.TryGetGlyphTypeface(out var resolved) && resolved.Weight == fontWeight)
                return candidate;
        }

        return typeface;
    }

    private FormattedText CreateFormattedText(string text)
    {
        var pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var typeface = ResolveTypeface(FontFamily, FontStyle, FontWeight, FontStretch);
        var ft = new FormattedText(
          text,
          Language.GetEquivalentCulture(),
          FlowDirection,
          typeface,
          FontSize,
          Brushes.Black,
          pixelsPerDip);

        ft.SetTextDecorations(TextDecorations);
        return ft;
    }

    private void UpdateFormattedText()
    {
        if (_FormattedText == null)
        {
            return;
        }

        _FormattedText.MaxLineCount = TextWrapping == TextWrapping.NoWrap ? 1 : int.MaxValue;
        _FormattedText.TextAlignment = TextAlignment;
        _FormattedText.Trimming = TextTrimming;
        _FormattedText.SetTextDecorations(TextDecorations);
    }

    private void EnsureGeometry()
    {
        if (_TextGeometry != null)
        {
            return;
        }

        if (ShouldUseTabularLayout())
        {
            _TextGeometry = BuildTabularGeometry();
            _clipGeometry = null;
            return;
        }

        EnsureFormattedText();
        _TextGeometry = _FormattedText.BuildGeometry(new Point(0, 0));
        _clipGeometry = null;
    }

    private bool ShouldUseTabularLayout() =>
        TabularDigits &&
        !string.IsNullOrEmpty(Text) &&
        Text.IndexOfAny(['0', '1', '2', '3', '4', '5', '6', '7', '8', '9']) >= 0;

    private Size MeasureTabular()
    {
        var digitSlotWidth = GetMaxDigitSlotWidth();
        var lineHeight = CreateFormattedText("0").Height;
        var lines = (Text ?? "").Split('\n');

        var maxLineWidth = 0d;
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].TrimEnd('\r');
            var lineWidth = MeasureTabularLine(line, digitSlotWidth);
            if (lineWidth > maxLineWidth)
                maxLineWidth = lineWidth;
        }

        return new Size(Math.Ceiling(maxLineWidth), Math.Ceiling(lineHeight * lines.Length));
    }

    private Geometry BuildTabularGeometry()
    {
        var digitSlotWidth = GetMaxDigitSlotWidth();
        var lineHeight = CreateFormattedText("0").Height;
        var lines = (Text ?? "").Split('\n');
        var group = new GeometryGroup { FillRule = FillRule.Nonzero };
        var containerWidth = _lastArrangeSize.Width > 0 ? _lastArrangeSize.Width : MeasureTabular().Width;

        for (var lineIndex = 0; lineIndex < lines.Length; lineIndex++)
        {
            var line = lines[lineIndex].TrimEnd('\r');
            var lineWidth = MeasureTabularLine(line, digitSlotWidth);
            var startX = TextAlignment switch
            {
                TextAlignment.Center => Math.Max(0, (containerWidth - lineWidth) / 2),
                TextAlignment.Right => Math.Max(0, containerWidth - lineWidth),
                _ => 0d,
            };

            var x = startX;
            var y = lineIndex * lineHeight;
            var pos = 0;

            while (pos < line.Length)
            {
                if (IsAsciiDigit(line[pos]))
                {
                    var ft = CreateFormattedText(line[pos].ToString());
                    var digitWidth = ft.WidthIncludingTrailingWhitespace;
                    var offsetX = (digitSlotWidth - digitWidth) / 2;
                    group.Children.Add(ft.BuildGeometry(new Point(x + offsetX, y)));
                    x += digitSlotWidth;
                    pos++;
                }
                else
                {
                    var runStart = pos;
                    while (pos < line.Length && !IsAsciiDigit(line[pos]))
                        pos++;

                    var runText = line.Substring(runStart, pos - runStart);
                    var ft = CreateFormattedText(runText);
                    group.Children.Add(ft.BuildGeometry(new Point(x, y)));
                    x += ft.WidthIncludingTrailingWhitespace;
                }
            }
        }

        return group;
    }

    private double GetMaxDigitSlotWidth()
    {
        var maxWidth = 0d;
        for (var d = '0'; d <= '9'; d++)
        {
            var width = CreateFormattedText(d.ToString()).WidthIncludingTrailingWhitespace;
            if (width > maxWidth)
                maxWidth = width;
        }

        return maxWidth;
    }

    private double MeasureTabularLine(string line, double digitSlotWidth)
    {
        var x = 0d;
        var pos = 0;

        while (pos < line.Length)
        {
            if (IsAsciiDigit(line[pos]))
            {
                x += digitSlotWidth;
                pos++;
            }
            else
            {
                var runStart = pos;
                while (pos < line.Length && !IsAsciiDigit(line[pos]))
                    pos++;

                var runText = line.Substring(runStart, pos - runStart);
                x += CreateFormattedText(runText).WidthIncludingTrailingWhitespace;
            }
        }

        return x;
    }

    private static bool IsAsciiDigit(char c) => c is >= '0' and <= '9';

    private bool HasVisibleStroke() =>
        StrokeThickness > 0 && Stroke is not (null or SolidColorBrush { Color.A: 0 } or SolidColorBrush { Opacity: 0 });

    private Geometry BuildOutsideClipGeometry()
    {
        // https://stackoverflow.com/questions/93650/apply-stroke-to-a-textblock-in-wpf/35262509#comment106994536_49636033.
        var boundsGeo = new RectangleGeometry(new Rect(-(2 * StrokeThickness), -(2 * StrokeThickness), ActualWidth + (4 * StrokeThickness), ActualHeight + (4 * StrokeThickness)));
        return Geometry.Combine(boundsGeo, _TextGeometry, GeometryCombineMode.Exclude, null);
    }
}
